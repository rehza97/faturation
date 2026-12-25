using System.Collections.Generic;

namespace Facturation.Contracts.Rpc;

/// <summary>One setting and its value.</summary>
public sealed class SettingValue
{
    /// <summary>The name, one of <see cref="Settings.SettingsCatalog"/>.</summary>
    public string Name { get; set; }

    /// <summary>The value as text.</summary>
    public string Value { get; set; }
}

/// <summary>The content of the <c>SaveSettings</c> command: the settings to change. The others keep their value.</summary>
public sealed class SaveSettingsPayload
{
    /// <summary>The changes. All are saved, or none.</summary>
    public List<SettingValue> Values { get; set; } = new();
}

/// <summary>The answer to <c>GetSettings</c>: only what the shop has saved; anything else still has its first value.</summary>
public sealed class SettingsInfo
{
    /// <summary>The saved settings.</summary>
    public List<SettingValue> Values { get; set; } = new();
}
