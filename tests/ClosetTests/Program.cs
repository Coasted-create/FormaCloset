if (args.Length==3 && args[0]=="--contracts")
{
    IpcContractTests.Run(args[1],args[2]);
    return;
}
if (args.Length==2 && args[0]=="--game")
{
    ArchiveTests.Run(args[1]);
    return;
}
if (args.Length is 4 or 5 && args[0] == "--inventory")
{
    RealLibrary.Run(args[1],args[2],args[3],args.ElementAtOrDefault(4));
    return;
}
if (args.Length >= 2 && args[0] == "--render")
{
    RenderTests.Run(args[1],args.ElementAtOrDefault(2));
    return;
}
var scratch=Path.Combine(Path.GetFullPath(".local"),"tests",Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(scratch);
if(args.Length==1 && args[0]=="--clients")
{
    await ClientTests.Run(scratch);
    return;
}
SuiteTests.Run(scratch);
LogicTests.Run(scratch);
PriorityTests.Run(scratch);
LoadTests.Run(scratch);
IpcTests.Run(scratch);
IpcContractTests.BodyResolution(scratch);
PaletteTests.Run();
if (!args.Contains("--logic")) McpTests.Run(scratch);
