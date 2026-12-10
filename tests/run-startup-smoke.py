#!/usr/bin/env python3
# Actual Plugin.cs against managed doubles, NOT IL2CPP/Harmony detours.
from pathlib import Path
import re, subprocess, tempfile
from xml.sax.saxutils import escape
repo = Path(__file__).resolve().parents[1]
source = (repo / 'Plugin.cs').read_text(encoding='utf-8-sig')
pairs = re.findall(r'PatchDeclared\(typeof\(([^)]+)\), typeof\(([^)]+)\), "([^"]+)"\)', source)
stubs = '''using System; using System.Collections.Generic; using System.Reflection;
namespace BepInEx { public class BepInPlugin:Attribute { public BepInPlugin(string a,string b,string c) {} } public class BepInDependency:Attribute { public BepInDependency(string a) {} } }
namespace BepInEx.Unity.IL2CPP { public class Logger { public void LogInfo(object o) {} } public class BasePlugin { public Logger Log=new(); public object Config=new(); public virtual void Load(){} public virtual bool Unload()=>true; } }
namespace HarmonyLib { public class Harmony { public static List<Type> Patched=new(); public Harmony(string id) {} public Processor CreateClassProcessor(Type t)=>new(t); public void UnpatchSelf()=>Patched.Clear(); } public class Processor { Type t; public Processor(Type type){t=type;} public void Patch()=>Harmony.Patched.Add(t); } public static class AccessTools { public static MethodInfo DeclaredMethod(Type t,string n,Type[] a)=>t.GetMethod(n,BindingFlags.DeclaredOnly|BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance|BindingFlags.Static,null,a,null); } }
namespace UnityEngine { public static class Application { public static string productName; } }
namespace VampireCommandFramework { public static class CommandRegistry { public static bool Registered; public static void RegisterAll()=>Registered=true; public static void UnregisterAssembly()=>Registered=false; } }
namespace PathOfVrising { public static class MyPluginInfo { public const string PLUGIN_GUID="test",PLUGIN_NAME="test",PLUGIN_VERSION="test"; } }
namespace PathOfVrising.UI { public static class ExperienceHud { public static bool Running; public static void Initialize(object c,object l)=>Running=true; public static void Shutdown()=>Running=false; } }
namespace PathOfVrising.Progression { public static class ServerProgression { public static bool Running; public static void Initialize(object l)=>Running=true; public static void Shutdown()=>Running=false; } }
'''
targets = {}
for patch, target, method in pairs:
    namespace, name = ('PathOfVrising.'+patch).rsplit('.',1)
    stubs += 'namespace '+namespace+' { public class '+name+' {} }\n'
    targets.setdefault(target,set()).add(method)
for target, methods in targets.items():
    namespace,name=target.rsplit('.',1)
    stubs += 'namespace '+namespace+' { public class '+name+' { '+''.join('public void '+m+'() {} ' for m in methods)+'} }\n'
program = '''using System; using System.Linq; using System.Reflection; using PathOfVrising;
void Check(bool ok,string name){if(!ok)throw new Exception(name); Console.WriteLine("PASS: "+name);}
foreach(var server in new[]{false,true}) {
 UnityEngine.Application.productName=server?"VRisingServer":"VRising";
 var plugin=new Plugin(); plugin.Load();
 var patches=HarmonyLib.Harmony.Patched;
 Check(patches.Count==(server?7:2),"patch count "+(server?"server":"client"));
 Check(patches.All(t=>t.Namespace==(server?"PathOfVrising.Progression":"PathOfVrising.UI")),"no cross-process patches");
 Check(PathOfVrising.Progression.ServerProgression.Running==server,"server initialization boundary");
 Check(PathOfVrising.UI.ExperienceHud.Running!=server,"HUD initialization boundary");
 Check(VampireCommandFramework.CommandRegistry.Registered==server,"commands server-only");
 plugin.Unload(); Check(patches.Count==0,"unload removes patches");
}
try { typeof(Plugin).GetMethod("PatchDeclared",BindingFlags.NonPublic|BindingFlags.Instance).Invoke(new Plugin(),new object[]{typeof(object),typeof(Derived),"OnUpdate"}); throw new Exception("inherited target accepted"); }
catch(TargetInvocationException ex) when(ex.InnerException is MissingMethodException) { Console.WriteLine("PASS: inherited target rejected before patching"); }
Console.WriteLine("RESULT: managed startup policy passed; no real Harmony/IL2CPP/game execution.");
class Base { public void OnUpdate() {} } class Derived:Base {}
'''
with tempfile.TemporaryDirectory(prefix='pov-startup-smoke-',dir=Path.home()/'.cache') as folder:
    tmp=Path(folder)
    (tmp/'Test.csproj').write_text('<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net8.0</TargetFramework></PropertyGroup><ItemGroup><Compile Include="'+escape(str(repo/'Plugin.cs'))+'" /></ItemGroup></Project>')
    (tmp/'Stubs.cs').write_text(stubs)
    (tmp/'Program.cs').write_text(program)
    result=subprocess.run(['dotnet','run','--project',str(tmp/'Test.csproj'),'-c','Release'],env={'HOME':str(Path.home()),'PATH':'/usr/bin:/bin','DOTNET_CLI_TELEMETRY_OPTOUT':'1'})
raise SystemExit(result.returncode)
