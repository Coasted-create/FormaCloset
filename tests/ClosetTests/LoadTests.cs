// Forma Closet lifecycle checks, adapted from the Forma smoke tests (Apache-2.0).
using System.Reflection;
using Dalamud.Game.Command;
using Dalamud.Plugin;
using FormaCloset;
using static LogicTests;

internal static class LoadTests
{
    internal sealed class Host(string scratch)
    {
        public readonly Dictionary<string,CommandInfo> Commands = [];
        public readonly HashSet<(string,Delegate)> Hooks = [];
        public readonly List<string> Readers = [];
        public readonly List<string> Invocations = [];
        public readonly Dictionary<Type,object> Services = [];
        public readonly string Folder = Path.Combine(scratch,"pluginConfigs","FormaCloset");
        public Configuration? Config;
        public string? Actor;
        public Func<string,object?[],object?>? Answer;
        public Func<string,bool>? HasFunction;
        public bool InlineFramework;
        public object Get(Type type, string? ipc=null)
        {
            if (ipc==null && Services.TryGetValue(type,out var old)) return old;
            var instance=DispatchProxy.Create(type,typeof(Service));
            var service=(Service)instance;
            service.Host=this;
            service.Channel=ipc;
            if (ipc==null) Services.Add(type,instance);
            return instance;
        }
    }

    public class Service : DispatchProxy
    {
        internal Host Host=null!;
        internal string? Channel;
        protected override object? Invoke(MethodInfo? method,object?[]? args)
        {
            if (method==null) throw new InvalidOperationException();
            string name=method.Name;
            if (name.StartsWith("add_")) { Host.Hooks.Add((name[4..],(Delegate)args![0]!)); return null; }
            if (name.StartsWith("remove_")) { Host.Hooks.Remove((name[7..],(Delegate)args![0]!)); return null; }
            switch (name)
            {
                case "GetIpcSubscriber": Host.Readers.Add((string)args![0]!); return Host.Get(method.ReturnType,(string)args[0]!);
                case "get_HasFunction": return Host.HasFunction?.Invoke(Channel!)==true;
                case "RunOnFrameworkThread" when Host.InlineFramework && args![0] is Func<(string?,string)> run:
                    return Task.FromResult(run());
                case "Subscribe": Host.Hooks.Add((Channel!, (Delegate)args![0]!)); return null;
                case "Unsubscribe": Host.Hooks.Remove((Channel!, (Delegate)args![0]!)); return null;
                case "GetPluginConfig": return Host.Config;
                case "SavePluginConfig": Host.Config=(Configuration)args![0]!; return null;
                case "get_ConfigFile": return new FileInfo(Host.Folder+".json");
                case "get_UiLanguage": return "en";
                case "get_IsInFrameworkUpdateThread": return true;
                case "get_IsLoggedIn": return Host.Actor!=null;
                case "get_LocalPlayer": return Host.Actor!=null ? Host.Get(method.ReturnType) : null;
                case "get_Name" when method.ReturnType==typeof(Dalamud.Game.Text.SeStringHandling.SeString):
                    return new Dalamud.Game.Text.SeStringHandling.SeStringBuilder().AddText(Host.Actor ?? "Tester").Build();
                case "GetPluginConfigDirectory": return Host.Folder;
                case "AddHandler": Host.Commands.Add((string)args![0]!, (CommandInfo)args[1]!); return true;
                case "RemoveHandler": return Host.Commands.Remove((string)args![0]!);
                case "InvokeAction":
                case "InvokeFunc":
                    Host.Invocations.Add(Channel!);
                    if(Host.Answer!=null) return Host.Answer(Channel!,args ?? []);
                    throw new InvalidOperationException("No IPC service in test");
            }
            if (method.ReturnType==typeof(void)) return null;
            if (method.ReturnType.IsInterface) return Host.Get(method.ReturnType);
            return method.ReturnType.IsValueType ? Activator.CreateInstance(method.ReturnType) : null;
        }
    }

    internal static void Run(string root)
    {
        var host=new Host(root);
        var constructor=typeof(Plugin).GetConstructors().Single();
        for(int pass=0;pass<2;pass++)
        {
            using (var loaded=(Plugin)constructor.Invoke(constructor.GetParameters().Select(p=>host.Get(p.ParameterType)).ToArray()))
            {
                Require(host.Commands.Keys.SequenceEqual(["/formacloset"]),"Separate command");
                Require(host.Hooks.Any(p=>p.Item1=="OpenConfigUi") && host.Hooks.Any(p=>p.Item1=="Update"),"Window and framework subscriptions");
                Require(host.Readers.Any(s=>s.StartsWith("Penumbra.")) && host.Readers.Any(s=>s.StartsWith("Glamourer.")),"Existing IPC consumers");
                Require(!host.Readers.Any(s=>s.StartsWith("CustomizePlus.")),"No Forma dependency");
                Require(loaded.Session.PhotoFolder==Path.Combine(host.Folder,"photos"),"Dedicated photo folder");
                foreach (var args in new[]{"","setup","stylist","outfits","priorities","off",""})
                    host.Commands["/formacloset"].Handler("/formacloset",args);
            }
            Require(host.Commands.Count==0 && host.Hooks.Count==0,"All callbacks released on unload "+string.Join(",",host.Hooks.Select(t=>t.Item1)));
            Require(host.Config!=null && host.Config.Worn.Count==0,"Separate settings saved");
            Require(host.Invocations.All(name=>name.Contains("Version") || name.Contains(".Get")),"No outgoing wardrobe changes on load");
        }
        Console.WriteLine("PASS plugin constructor, commands, unload and reload with isolated service doubles");
    }
}
