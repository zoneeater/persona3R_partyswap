using System.ComponentModel;
using System.Text.Json;
using System.Text.Json.Serialization;
using Reloaded.Mod.Interfaces;
namespace p3rpc.partyswap;

/// <summary>What the player can change, in Reloaded-II's "Configure Mod" window or on the settings page of the Change screen.</summary>
public class Config
{
    [DisplayName("Keep the new party"), Description("On = whoever you swapped in stays in the party after the battle. Off = your original party comes back."), DefaultValue(true)]
    public bool KeepParty { get; set; } = true;
    [DisplayName("Members can swap themselves"), Description("On = party members can also use their own turn to trade places with someone."), DefaultValue(true)]
    public bool SelfSwap { get; set; } = true;
    [DisplayName("Swapping uses the turn"), Description("On = the one who calls for the swap guards and their turn ends. Off = the protagonist can still act."), DefaultValue(true)]
    public bool UseTurn { get; set; } = true;
    [DisplayName("Swapped people earn half EXP"), Description("On = both the one who stepped in and the one who stepped out earn half the EXP of that battle, as in Persona 5. Off = both earn their full share."), DefaultValue(true)]
    public bool HalfExp { get; set; } = true;

    [DisplayName("Change party on any floor"), Description("On = the Party button in the pause menu (Stats) works on every Tartarus floor, not only at the entrance."), DefaultValue(true)]
    public bool EditAnywhere { get; set; } = true;

    [Browsable(false), JsonIgnore] public string? FilePath { get; set; }
    public static Config Load(string path)
    {
        Config? c = null; try { c = JsonSerializer.Deserialize<Config>(File.ReadAllText(path)); } catch { }
        c ??= new Config(); c.FilePath = path; return c;
    }
    public void Write()
    {
        if (FilePath == null) return;
        try { Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!); File.WriteAllText(FilePath, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true })); } catch { }
    }
    public override string ToString() => $"KeepParty={KeepParty}, SelfSwap={SelfSwap}, UseTurn={UseTurn}, HalfExp={HalfExp}, EditAnywhere={EditAnywhere}";
}

public class ConfigPage : Config, IUpdatableConfigurable
{
    [Browsable(false), JsonIgnore] public string ConfigName => "Party Swap settings";
    [Browsable(false), JsonIgnore] public Action Save => Write;
    public event Action<IUpdatableConfigurable>? ConfigurationUpdated { add { } remove { } }
    public ConfigPage() { }
    public ConfigPage(string path) { var c = Load(path); foreach (var p in typeof(Config).GetProperties()) p.SetValue(this, p.GetValue(c)); }
}

public class Configurator : IConfiguratorV3
{
    public const string FileName = "Config.json";
    private string _dir = ""; private IConfigurable[]? _pages;
    public void SetModDirectory(string modDirectory) { }
    public void SetConfigDirectory(string configDirectory) => _dir = configDirectory;
    public void SetContext(in ConfiguratorContext context) { }
    public void Migrate(string oldDirectory, string newDirectory) { }
    public bool TryRunCustomConfiguration() => false;
    public IConfigurable[] GetConfigurations() => _pages ??= new IConfigurable[] { new ConfigPage(Path.Combine(_dir, FileName)) };
}
