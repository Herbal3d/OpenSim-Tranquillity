/*
 * Copyright (c) 2025, Tranquillity - OpenSimulator NGC
 * Utopia Skye LLC
 *
 * This Source Code Form is subject to the terms of the
 * Mozilla Public License, v. 2.0. If a copy of the MPL was not distributed
 * with this file, You can obtain one at http://mozilla.org/MPL/2.0/.
 */

using System.CommandLine;

using Autofac;
using Autofac.Extensions.DependencyInjection;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Configuration.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

using Nini.Config;
using OpenSim.Configuration;
using OpenSim.Framework;
using OpenSim.Server.Base;
using OpenSim.Server.Base.Hosting;

namespace OpenSim.Server.RegionServer;

/// <summary>
/// Generic-host entry point for the RegionServer.
/// </summary>
/// <remarks>
/// Replaces <c>Application.Main()</c> as the executable shell and mirrors the
/// GridServer startup: command-line parsing is handled by System.CommandLine, the
/// service provider is backed by Autofac (so plugin <c>IModule</c>s discovered by
/// <see cref="RegisterServices"/> can register themselves), and the merged .ini
/// configuration is fed to the host <c>IConfiguration</c>. The region runtime is
/// hosted behind <see cref="RegionService"/> and started/stopped through the host
/// lifecycle instead of a static main loop. Foreground mode hosts an interactive
/// console prompt loop; background mode relies on the host to keep the process alive
/// (no <c>ManualResetEvent</c> ownership and no <c>Environment.Exit</c> in this path).
/// </remarks>
public static class Program
{
    public static IHost RegionHost { get; private set; }

    public static int Main(string[] args)
    {
        var inifileOption = new Option<List<string>>("--inifile")
        {
            Description = "Specify the location of zero or more .ini file(s) to read. Without it, OpenSim.ini is read."
        };
        var inimasterOption = new Option<string>("--inimaster")
        {
            Description = "The path to the master ini file. The master ini file will be read first and then overridden by any .ini files specified by --inifile or --inidirectory options.",
            DefaultValueFactory = ParseResult => "RegionServerDefaults.ini",
        };
        var inidirectoryOption = new Option<string>("--inidirectory")
        {
            Description = "The path to folder for config ini files. The RegionServer will read all of *.ini files " +
                              "in this directory and override the settings from --inimaster and --inifile",
            DefaultValueFactory = ParseResult => "config",
        };
        var consoleOption = new Option<string>("--console")
        {
            Description = "console type, one of basic, local or rest.",
            DefaultValueFactory = ParseResult => "local",
        };

        consoleOption.AcceptOnlyFromAmong("basic", "local", "rest");

        var backgroundOption = new Option<bool>("--background")
        {
            Description = "Run without an interactive console prompt loop.",
            DefaultValueFactory = ParseResult => false,
        };

        RootCommand rootCommand = new RootCommand("Launch the OpenSim Region Server");

        rootCommand.Options.Add(inifileOption);
        rootCommand.Options.Add(inimasterOption);
        rootCommand.Options.Add(inidirectoryOption);
        rootCommand.Options.Add(consoleOption);
        rootCommand.Options.Add(backgroundOption);

        ParseResult parseResult = rootCommand.Parse(args);

        if (parseResult.Errors.Count != 0)
        {
            foreach (var parseError in parseResult.Errors)
            {
                Console.Error.WriteLine(parseError.Message);
            }

            return 1;
        }
        else
        {
            rootCommand.SetAction(parseResult => Configure(
                args: args,
                iniFile: parseResult.GetValue(inifileOption),
                iniMaster: parseResult.GetValue(inimasterOption),
                iniDirectory: parseResult.GetValue(inidirectoryOption),
                consoleType: parseResult.GetValue(consoleOption),
                background: parseResult.GetValue(backgroundOption)
                )
            );
        }

        return rootCommand.Parse(args).Invoke();
    }


    /// <summary>
    /// Builds the whole RegionServer configuration in one call. The parsed command line becomes the
    /// highest-precedence <c>[Startup]</c> values, which is what the legacy loader read back from its
    /// argument source.
    /// </summary>
    internal static OpenSimConfiguration BuildConfiguration(
        List<string> iniFile, string iniMaster, string iniDirectory, string consoleType, bool background)
    {
        var options = new HostConfigurationOptions
        {
            Master = iniMaster,
            MasterOptional = false,
            DefaultIniFile = "OpenSim.ini",
            IniDirectory = iniDirectory,
            BaseDirectory = Util.configDir(),
            AllowNoSources = false,
            Log = message => Console.WriteLine($"[CONFIG]: {message}"),
        };
        foreach (string file in iniFile ?? [])
            options.IniFiles.Add(file);

        options.EnsureSections.Add("Startup");
        options.EnsureSections.Add("StandAlone");
        options.EnsureSections.Add("Network");

        if (!string.IsNullOrWhiteSpace(iniMaster))
            options.Overrides["Startup:inimaster"] = iniMaster;
        if (!string.IsNullOrWhiteSpace(iniDirectory))
            options.Overrides["Startup:inidirectory"] = iniDirectory;
        if (!string.IsNullOrWhiteSpace(consoleType))
            options.Overrides["Startup:console"] = consoleType;
        options.Overrides["Startup:background"] = background ? "true" : "false";
        for (int i = 0; i < options.IniFiles.Count; i++)
            options.Overrides[i == 0 ? "Startup:inifile" : $"Startup:inifile{i + 1}"] = options.IniFiles[i];

        return HostConfiguration.Build(options);
    }

    static int Configure(
        string[] args,
        List<string> iniFile,
        string iniMaster,
        string iniDirectory,
        string consoleType,
        bool background
        )
    {
        // Hook the appdomain to the crash reporter before anything else runs.
        Application.RegisterCrashDumpHandler();

        string logPath = Environment.GetEnvironmentVariable("LOGDIR");
        if (string.IsNullOrWhiteSpace(logPath))
            logPath = ".";

        OpenSimConfiguration configurationResult;
        try
        {
            configurationResult = BuildConfiguration(iniFile, iniMaster, iniDirectory, consoleType, background);
        }
        catch (Exception e) when (e is IOException or InvalidOperationException or InvalidDataException or HttpRequestException)
        {
            Console.Error.WriteLine($"[CONFIG]: Could not load configuration: {e.Message}");
            return 1;
        }

        IHostBuilder builder = Host.CreateDefaultBuilder();

        // The host configuration is the single, already-built result; no file is read below.
        builder.ConfigureAppConfiguration(configuration =>
        {
            configuration.Sources.Clear();
            configuration.AddConfiguration(configurationResult.Root);
        });

        builder.UseServiceProviderFactory(new AutofacServiceProviderFactory());

        builder.ConfigureContainer<ContainerBuilder>(registryBuilder =>
        {
            // The registry we're building into
            var registry = registryBuilder.ComponentRegistryBuilder;

            // Search the Service Runtime directory first
            var directoryPath = AppDomain.CurrentDomain.BaseDirectory;
            RegisterServices.Register(registry, directoryPath, "OpenSim.*.dll");

            // Register any plugins dropped into the addons directory also
            directoryPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "addon-modules");
            RegisterServices.Register(registry, directoryPath);
        })
        .ConfigureLogging((context, loggingBuilder) =>
        {
            loggingBuilder.ClearProviders();
            loggingBuilder.AddOpenSimLogging(
                "OpenSim.Server.RegionServer",
                logPath,
                context.Configuration["Startup:logfile"],
                context.Configuration["Startup:StatsLogFile"],
                context.Configuration);

            LoggerProvider.LoggerFactory = loggingBuilder.Services.BuildServiceProvider().GetRequiredService<ILoggerFactory>();
        })
        .ConfigureServices(services =>
        {
            services.AddSingleton(configurationResult);
            services.AddSingleton<IConfiguration>(configurationResult.Root);
            services.AddSingleton<IConfigSource>(_ => configurationResult.ToConfigSource());
            services.AddSingleton(new RegionHostOptions(iniFile, iniMaster, iniDirectory, consoleType, background));
            services.AddSingleton<IProcessSetupService, ProcessSetupService>();
            services.AddSingleton<IStartupFailureCoordinator, StartupFailureCoordinator>();
            services.AddSingleton<IRuntimeMonitoringController, RuntimeMonitoringController>();
            services.AddSingleton<IRegionDiagnosticsService, RegionDiagnosticsService>();
            services.AddSingleton<IRegionRuntime, RegionRuntime>();

            services.AddHostedService<RegionService>();

            // Interactive console prompt loop is a host configuration concern, not
            // an inheritance concern: only host it in foreground mode.
            if (!background)
                services.AddHostedService<RegionConsoleRunnerService>();
        });

        RegionHost = builder.Build();

        RegionHost.Run();
        return 0;
    }
}
