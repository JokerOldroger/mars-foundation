using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace DialConsole;

public sealed class Settings
{
    public const int Protocol = 1;
    public int ConfigVersion {get; set;} = 1;
    public string Key {get; set;} = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
    public string RadioKey {get; set;} = Convert.ToHexString(RandomNumberGenerator.GetBytes(16));
    public string DialMac {get; set;} = "";
    public string DualMac {get; set;} = "";
    public string UsbPort {get; set;} = "";
    public string Host {get; set;} = "";
    public string Widget {get; set;} = "Timer";
    public string Location {get; set;} = "";
    public string Symbol {get; set;} = "";
    public string WeatherUrl {get; set;} = "";
    public string StockUrl {get; set;} = "";
    public string FaderChecked {get; set;} = "";
    public Dictionary<string,string> HardwareRevisions {get;set;} = [];
    public string HexChecked {get; set;} = "";
    public List<string> Repositories {get; set;} = [];
    public string Report {get; set;} = "";
    public string Manuscript {get; set;} = "";
    public Dictionary<string,HashSet<string>> Reviewed {get; set;} = [];
    public Dictionary<string,string> Bookmark {get; set;} = [];
    public static readonly string Folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"DialConsole");
    [System.Text.Json.Serialization.JsonIgnore] public string StorageFolder {get; set;} = Folder;
    public static Settings Load()
    {
        var path=Path.Combine(Folder,"settings.json");
        if (!File.Exists(path)) return new();
        return JsonSerializer.Deserialize<Settings>(File.ReadAllText(path)) ?? throw new InvalidDataException("Invalid settings file");
    }
    public void Save()
    {
        Directory.CreateDirectory(StorageFolder);
        string path=Path.Combine(StorageFolder,"settings.json");
        File.WriteAllText(path+".new",JsonSerializer.Serialize(this));
        File.Move(path+".new",path,true);
    }
}
internal static class Fields
{
    public static string S(this JsonObject o,string key)=>o[key]?.GetValue<string>()??"";
    public static int I(this JsonObject o,string key)=>o[key]?.GetValue<int>()??0;
}
