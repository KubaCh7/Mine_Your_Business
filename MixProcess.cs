using System;
using System.IO;
using System.Linq;
using System.Reflection;
using Unity.CompilationPipeline.Common.ILPostProcessing;
class Game : ICompiledAssembly {
 public string Name { get {return "Assembly-CSharp";} }
 public string[] References { get; set; }
 public string[] Defines {get;set;}
 public InMemoryAssembly InMemoryAssembly {get;set;}
 static void Main(string[] args) {
  var lines=File.ReadAllLines("play.rsp");
  var game=new Game{References=lines.Where(s=>s.StartsWith("-r:")).Select(s=>s.Substring(3).Trim('"').Replace(".ref.dll",".dll")).ToArray(),Defines=lines.Where(s=>s.StartsWith("-define:")).Select(s=>s.Substring(8)).ToArray(),InMemoryAssembly=new InMemoryAssembly(File.ReadAllBytes("Assembly-CSharp.dll"),File.ReadAllBytes("Assembly-CSharp.pdb"))};
  var gen=Assembly.LoadFrom(args[0]);
  foreach(var name in new[]{"INetworkMessageILPP","INetworkSerializableILPP","NetworkBehaviourILPP","RuntimeAccessModifiersILPP"}){
   var p=(ILPostProcessor)Activator.CreateInstance(gen.GetType("Unity.Netcode.Editor.CodeGen."+name),true);
   if(!p.WillProcess(game))continue;
   var result=p.Process(game); if(result==null) continue;
   foreach(var d in result.Diagnostics){Console.WriteLine(d.DiagnosticType+" "+d.MessageData);if(d.DiagnosticType.ToString()=="Error")throw new Exception();}
   if(result.InMemoryAssembly!=null)game.InMemoryAssembly=result.InMemoryAssembly;
  }
  File.WriteAllBytes("MixReady.dll",game.InMemoryAssembly.PeData);
 }
}
