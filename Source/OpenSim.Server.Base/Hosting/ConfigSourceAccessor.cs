/*
 * Copyright (c) 2025, Tranquillity - OpenSimulator NGC
 * Utopia Skye LLC
 *
 * This Source Code Form is subject to the terms of the
 * Mozilla Public License, v. 2.0. If a copy of the MPL was not distributed
 * with this file, You can obtain one at http://mozilla.org/MPL/2.0/.
 */

using Nini.Config;

namespace OpenSim.Server.Base.Hosting;

/// <summary>Exposes the facade <see cref="IConfigSource"/> built by <c>HostConfiguration</c>; it reads no files.</summary>
public sealed class ConfigSourceAccessor(IConfigSource configSource) : ILegacyConfigSourceAccessor
{
    /// <inheritdoc/>
    public IConfigSource ConfigSource { get; } = configSource ?? throw new ArgumentNullException(nameof(configSource));
}
