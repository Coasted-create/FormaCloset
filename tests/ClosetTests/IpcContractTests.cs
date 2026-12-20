using System.Reflection;
using System.Runtime.Loader;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using FormaCloset.Core;
using FormaCloset.Game;
using static LogicTests;

internal static class IpcContractTests
{
    // Use real API labels and parameter types without invoking installed plugins.
    internal static void Run(string penumbra,string glamourer)
    {
        var host=new LoadTests.Host(Path.GetFullPath(".local"));
        using var ipc=new Ipc((IDalamudPluginInterface)host.Get(typeof(IDalamudPluginInterface)));
        int verified=0, absent=0;
        foreach(var (name,file) in new[]{("Penumbra",penumbra),("Glamourer",glamourer)})
        {
            // Each plugin can ship a different version of its helper libraries.
            // Share the runner's Dalamud types while resolving private dependencies next to each API.
            var path=Path.GetFullPath(file);
            var context=new AssemblyLoadContext(name+".Contracts",isCollectible:true);
            context.Resolving+=(ctx,request)=>
            {
                if(string.IsNullOrWhiteSpace(request.Name) || Path.GetFileName(request.Name)!=request.Name) return null;
                var dependency=Path.Combine(Path.GetDirectoryName(path)!,request.Name+".dll");
                return File.Exists(dependency) ? ctx.LoadFromAssemblyPath(dependency) : null;
            };
            var lib=context.LoadFromAssemblyPath(path);
            Require(lib.GetName().Name==name+".Api","Unexpected API assembly");
            var gates=lib.GetExportedTypes().Where(t=>t.Namespace?.Contains("IpcSubscribers")==true)
                .Select(t=>(t,label:t.GetField("Label",BindingFlags.Public | BindingFlags.Static) is {IsLiteral:true} field
                    ? field.GetRawConstantValue() as string : null)).Where(p=>p.label!=null).ToArray();
            if(name=="Glamourer")
            {
                var flags=lib.GetType("Glamourer.Api.Enums.ApplyFlag",true)!;
                foreach(string action in new[]{"Once","Equipment","Customization"})
                    Require(Convert.ToUInt64(Enum.Parse(flags,action))==
                        Convert.ToUInt64(typeof(Ipc).GetField("Flag"+action)!.GetRawConstantValue()),"Glamourer flag "+action);
            }
            foreach(var field in typeof(Ipc).GetFields(BindingFlags.Instance | BindingFlags.NonPublic))
            {
                if(field.GetValue(ipc) is not LoadTests.Service {Channel: { } label} ||
                    !label.StartsWith(name+".",StringComparison.Ordinal)) continue;
                var type=gates.FirstOrDefault(g=>g.label==label).t;
                if(type==null && label=="Glamourer.UpdateDesign")
                {
                    Require(!ipc.UpdateDesign(Guid.NewGuid(),"example").HasValue && !host.Invocations.Contains(label),
                        "Optional design update must skip absent providers");
                    absent++;
                    continue;
                }
                if(type==null) throw new InvalidDataException("Missing API channel "+label);
                var signature=type.BaseType!;
                if(signature==typeof(object))
                    signature=type.GetMethod("Subscriber",BindingFlags.Static|BindingFlags.Public)!.ReturnType;
                var args=signature.GenericTypeArguments;
                if(signature.Name.StartsWith("ActionSubscriber") || signature.Name.StartsWith("EventSubscriber"))
                    args=[.. args, typeof(object)];
                Require(args.SequenceEqual(field.FieldType.GenericTypeArguments),"IPC signature mismatch for "+label);
                verified++;
            }
            context.Unload();
        }
        Require(verified+absent==host.Readers.Count && verified>=32,"Unexpected IPC coverage");
        Console.WriteLine($"PASS {verified} required or available API signatures, unavailable optional channels {absent}, 3 Glamourer flags");
    }

    private sealed class TestArchive : IGameFiles
    {
        public readonly List<string> Reads=[];
        public byte[] Read(string path) { Reads.Add(path); return [4,5,6]; }
        public bool Has(string path) => true;
    }

    internal static void BodyResolution(string root)
    {
        int initial=Checks;
        var folder=Directory.CreateDirectory(Path.Combine(root,"fit","Sample")).FullName;
        var file=Path.Combine(folder,"body.mdl");
        File.WriteAllBytes(file,[1,2,3]);
        const string model="chara/test/body.mdl";
        const string swap="chara/test/variant.mdl";
        string? resolved=file;
        var archive=new TestArchive();
        var host=new LoadTests.Host(root){InlineFramework=true};
        host.Answer=(channel,a)=>channel switch
        {
            "Penumbra.ApiVersion.V5" => (5,0),
            "Glamourer.ApiVersion.V2" => (1,0),
            "Penumbra.GetModDirectory" => Path.GetDirectoryName(folder),
            "Penumbra.ResolvePlayerPath" when a[0] is model => resolved,
            "Glamourer.UpdateDesign" => 0,
            _ => throw new InvalidDataException(channel)
        };
        using var ipc=new Ipc((IDalamudPluginInterface)host.Get(typeof(IDalamudPluginInterface)));
        using var bodies=new FitBodies(ipc,(IFramework)host.Get(typeof(IFramework)),archive,dir=>"mod "+dir);
        Require(bodies.Read(model) is { Mod:"mod Sample", Bytes:[1,2,3] } && archive.Reads.Count==0,
            "Read the actual Penumbra body from the player collection");
        resolved=model;
        Require(bodies.Read(model) is { Mod:"", Bytes:[4,5,6] } && archive.Reads.SequenceEqual([model]),
            "Read game body only after an explicit game path");
        resolved=swap;
        Require(bodies.Read(model)!=null && archive.Reads.SequenceEqual([model,swap]),"Follow a game path swap");
        foreach(var missing in new[]{null,"",file+".missing"})
        {
            resolved=missing;
            Require(bodies.Read(model)==null && archive.Reads.Count==2,"A missing body stays unavailable");
        }
        Require(ipc.UpdateDesign(Guid.NewGuid(),"example")==null && !host.Invocations.Contains("Glamourer.UpdateDesign"),
            "Skip unavailable optional design updates");
        host.HasFunction=key=>key=="Glamourer.UpdateDesign";
        Require(ipc.UpdateDesign(Guid.NewGuid(),"example")==0 && host.Invocations.Last()=="Glamourer.UpdateDesign",
            "Use in-place design updates when offered");
        Console.WriteLine($"PASS {Checks-initial} body resolution and optional design API cases");
    }
}
