using System; using System.Reflection; using System.Linq; using System.IO; using System.Text;
if (args.Length != 3) throw new ArgumentException("Usage: API.dll src/Afterlife.cs generated-directory");
var apiPath=Path.GetFullPath(args[0]);
var output=Path.GetFullPath(args[2]);Directory.CreateDirectory(output);
var a=Assembly.LoadFrom(apiPath);
string TN(Type t){ if(t==typeof(void))return "void"; if(t.IsByRef) return TN(t.GetElementType()!);if(t.IsArray)return TN(t.GetElementType()!)+"[]";if(t.IsGenericParameter)return t.Name;if(t.IsGenericType)return "global::"+t.GetGenericTypeDefinition().FullName!.Split('`')[0].Replace('+','.')+"<"+string.Join(",",t.GetGenericArguments().Select(TN))+">";return "global::"+t.FullName!.Replace('+','.'); }
var b=new StringBuilder("// Generated from API metadata; test doubles only, no game implementation.\nusing System; using SFDGameScriptInterface;\n");
foreach(var n in new[]{"IGame","IPlayer","IUser","IObject","IObjectText","IProfile"}){
 var t=a.GetType("SFDGameScriptInterface."+n)!; var cn="Fake"+n.Substring(1);b.AppendLine("public sealed class "+cn+" : "+TN(t)+" {");
 foreach(var p in t.GetProperties().Where(p=>(p.GetMethod?.IsAbstract??false)||(p.SetMethod?.IsAbstract??false))){
 b.Append("public override "+TN(p.PropertyType)+" "+p.Name+" {");
 if(p.GetMethod?.IsAbstract??false)b.Append("get {return Mock.Get<"+TN(p.PropertyType)+">(this,\""+p.Name+"\");}");
 if(p.SetMethod?.IsAbstract??false)b.Append("set {Mock.Set(this,\""+p.Name+"\",value);}");
 b.AppendLine("}"); }
 foreach(var m in t.GetMethods().Where(m=>m.IsAbstract&&!m.IsSpecialName)){
 var ps=m.GetParameters();var gen=m.IsGenericMethod?"<"+string.Join(",",m.GetGenericArguments().Select(x=>x.Name))+">":"";
 var sig=string.Join(",",ps.Select((p,i)=>(p.IsOut?"out ":p.ParameterType.IsByRef?"ref ":"")+TN(p.ParameterType)+" a"+i));
 b.Append("public override "+TN(m.ReturnType)+" "+m.Name+gen+"("+sig+") {");
 for(int i=0;i<ps.Length;i++)if(ps[i].IsOut)b.Append("a"+i+"=default("+TN(ps[i].ParameterType)+");");
 var argsExpr="new object[]{"+string.Join(",",ps.Select((p,i)=>"a"+i))+"}";
 if(m.ReturnType==typeof(void))b.Append("Mock.Call<object>(this,\""+m.Name+"\","+argsExpr+");");
 else b.Append("return Mock.Call<"+TN(m.ReturnType)+">(this,\""+m.Name+"\","+argsExpr+");");
 b.AppendLine("}"); }
 b.AppendLine("}");
}
File.WriteAllText(Path.Combine(output,"FakeAuto.cs"),b.ToString());
var script=File.ReadAllText(args[1]);
var modern=a.GetType("SFDGameScriptInterface.IGame")!.GetProperty("Events")!=null;
if(!modern) foreach(var name in new[]{"Update","UserMessage","PlayerKeyInput"})
    script=script.Replace("Game.Events.Start"+name+"Callback(","Events."+name+"Callback.Start(");
var ctor=modern ? "public static IGame Game; public GameScript(IGame game){Game=game;}" : "public GameScript(IGame game):base(game){}";
File.WriteAllText(Path.Combine(output,"Wrapped.cs"),"using SFDGameScriptInterface; public class GameScript : GameScriptInterface {"+ctor+"\n"+script+"\n}");
Console.WriteLine("Reference: "+a.FullName+"; event API="+(modern?"current":"legacy compatibility adaptation"));
Console.WriteLine("Generated abstract API doubles and wrapper; no game implementation or physics included.");
