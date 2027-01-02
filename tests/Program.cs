using Meitou.Content;
using Meitou.Data;
using Meitou.Data.Fcs;
using Meitou.Modding;
using Meitou.Simulation.Population;

const string id = "RangedWeaponExpansion_Meitou";
if (args is ["init"])
{
    string dest = Path.Combine("mod", id, id + ".mod");
    if (!File.Exists(dest))
    {
        using var output = new FileStream(dest, FileMode.CreateNew, FileAccess.Write);
        FcsWriter.Write(new FcsFile { Author = "Lolulile", Description = "RangedWeaponExpansion for Meitou" }, output);
    }
    Console.WriteLine($"Source .mod records = {FcsReader.ReadFile(dest).Records.Count}");
    return;
}
if (args is not ["check"]) throw new ArgumentException("Use init or check");
string dir = Path.GetFullPath(Path.Combine("artifacts", id));
string path = Path.Combine(dir, id + ".mod");
var m = CodeModManifest.Read(Path.Combine(dir, "meitou.json"));
if (m.GameVersion is not null || m.Id != id || !ModApi.Supports(m.ApiVersion) || m.ApiVersion != 11 ||
    m.Version != new CodeModVersion(0, 0, 3) || m.Entry != "Lolu.RangedWeaponExpansion.Plugin" ||
    m.Assemblies.Single() != id + ".dll" || !File.Exists(Path.Combine(dir, id + ".dll")))
    throw new InvalidDataException("Manifest mismatch");
var order = new LoadOrder();
order.Entries.Add(new(id + ".mod", path));
Scenarios.AddData(order);
var db = GameDatabase.Load(order);
var pop = new PopulationData { Db = db, Factions = [], Sites = [] };
var info = new ModInfo(id, path, ModSource.Local);
ModInfo[] mods=[info];
if(Environment.GetEnvironmentVariable("RWE_TEST_DE") is {Length:>0} folder)
{
    var de=new ModInfo("DodgeExpansion_Meitou",Path.Combine(folder,"DodgeExpansion_Meitou.mod"),ModSource.Local);
    mods=Environment.GetEnvironmentVariable("DE_FIRST")=="1"?[de,info]:[info,de];
}
var client = typeof(ModContext).Assembly.GetName().Version ?? throw new InvalidDataException("Missing client version");
Console.WriteLine($"MeitouClient {client} | RWE {m.Version} | gameVersion omitted");
var host = ModHost.Load(new ModHostOptions(mods, db, pop, () => null,
    GameVersion: new CodeModVersion(client.Major, client.Minor, client.Build)));
if (host.Mods.Count != mods.Length || !host.Mods.Any(x=>x.Instance?.GetType().FullName==m.Entry))
    throw new InvalidOperationException("Load failed: " + string.Join(" | ", host.Notices));
Console.WriteLine($"PASS {m.Id} API {m.ApiVersion}");
Scenarios.Run(host.Mods.Single(x=>x.Instance?.GetType().FullName==m.Entry).Instance!.GetType(),db);
