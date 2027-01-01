using Mono.Cecil;
using Mono.Cecil.Cil;
using System.Security.Cryptography;

// Only transform a *copy* of the pinned upstream binary. Steam API initialization,
// platform detection, and the normal installation and ownership checks stay intact.
if (args.Length != 2) throw new ArgumentException("Expected clean input DLL and new output DLL");
var source = Path.GetFullPath(args[0]);
var dest = Path.GetFullPath(args[1]);
if (File.Exists(dest) || dest.Contains("steamapps", StringComparison.OrdinalIgnoreCase))
    throw new IOException("Use a new destination outside Steam.");
using (var stream = File.OpenRead(source))
    if (Convert.ToHexString(SHA256.HashData(stream)) != "947CB103983CF2BDB667E073F913672290FCC0B48984A7FDF6D024CEB2C4365E")
        throw new InvalidDataException("Expected upstream 1.4.5 c4c4f7b release build.");

using var resolver = new DefaultAssemblyResolver();
resolver.AddSearchDirectory(Path.GetDirectoryName(typeof(object).Assembly.Location));
foreach (var folder in Directory.EnumerateDirectories(Path.Combine(Path.GetDirectoryName(source)!, "Libraries"),"*", SearchOption.AllDirectories))
    resolver.AddSearchDirectory(folder);
using var asm = AssemblyDefinition.ReadAssembly(source, new ReaderParameters { AssemblyResolver = resolver });
var methods = asm.MainModule.GetTypes().SelectMany(t => t.Methods).ToList();
MethodDefinition Method(string type, string name) =>
    methods.Single(m => m.DeclaringType.FullName == "Terraria." + type && m.Name == name);
void Replace(MethodDefinition method, params Instruction[] body) {
    var code = method.Body = new MethodBody(method);
    foreach (var i in body) code.Instructions.Add(i);
    code.Instructions.Add(Instruction.Create(OpCodes.Ret));
    Console.WriteLine(method.FullName);
}

// Prevent vanilla cloud migration on launch and keep the Cloud field null, as
// it is on platforms without a cloud provider. New saves always use local files.
Replace(Method("Social.Steam.CoreSocialModule","PortFilesToCurrentStructure"));
var register = Method("Social.SocialAPI","LoadSteam").Body.Instructions
    .Single(i => i.OpCode == OpCodes.Stsfld && i.Operand is FieldReference { Name:"Cloud" }).Previous;
if (register.OpCode != OpCodes.Call || !register.Operand.ToString()!.Contains("CloudSocialModule"))
    throw new InvalidDataException("Unexpected Cloud registration.");
register.OpCode = OpCodes.Ldnull;
register.Operand = null;
// Workshop subscriptions are deliberately excluded from content discovery.
Replace(Method("Social.Steam.WorkshopHelper/UGCBased/Downloader","Refresh"), Instruction.Create(OpCodes.Ldc_I4_1));
// Only redirect the content lookup, not any Steam installation validation.
var content = Method("Main","InitTMLContentManager").Body.Instructions.Single(i =>
    i.OpCode == OpCodes.Call && i.Operand is MethodReference {Name:"GetSteamTerrariaInstallDir"});
content.OpCode = OpCodes.Ldstr;
content.Operand = "../Terraria";
Replace(Method("ModLoader.Engine.FileAssociationSupport","UpdateFileAssociation"));
asm.Write(dest);
