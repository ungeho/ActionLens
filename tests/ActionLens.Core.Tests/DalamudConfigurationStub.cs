// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 kudryavka

namespace Dalamud.Configuration;

/// <summary>Dalamud を使わずに、設定クラスの実物をテストするための代わり。</summary>
public interface IPluginConfiguration
{
    int Version { get; set; }
}
