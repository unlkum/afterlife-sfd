using System;
using System.Linq;
using System.Reflection;
using System.Collections.Generic;
using SFDGameScriptInterface;

// These tests execute the delivered script against abstract API doubles.
// They intentionally do not claim to simulate Box2D, networking or cameras.
public static class Mock
{
    static readonly Dictionary<object, Dictionary<string, object>> values = new();
    static readonly Dictionary<object, Dictionary<string, Func<object[], object>>> calls = new();
    public static void Set(object o, string name, object value)
    {
        if (!values.ContainsKey(o)) values[o] = new();
        values[o][name] = value;
    }
    public static T Get<T>(object o, string name)
    {
        if (values.TryGetValue(o, out var map) && map.TryGetValue(name, out var v)) return v == null ? default : (T)v;
        if (typeof(T).IsArray) return (T)(object)Array.CreateInstance(typeof(T).GetElementType(), 0);
        return default;
    }
    public static void On(object o, string name, Func<object[], object> fn)
    {
        if (!calls.ContainsKey(o)) calls[o] = new();
        calls[o][name] = fn;
    }
    public static T Call<T>(object o, string name, object[] args)
    {
        if (calls.TryGetValue(o, out var map) && map.TryGetValue(name, out var fn))
        {
            object v = fn(args); return v == null ? default : (T)v;
        }
        if (name.StartsWith("Set") && args.Length == 1) { Set(o, name.Substring(3), args[0]); return default; }
        if (name.StartsWith("Get") && args.Length == 0) return Get<T>(o, name.Substring(3));
        return Get<T>(o, name);
    }
}

sealed class World
{
    public readonly FakeGame Game = new();
    public readonly List<IPlayer> Players = new();
    public readonly List<IObject> Objects = new();
    public readonly List<IUser> Users = new();
    public readonly List<string> Chat = new();
    public readonly Dictionary<int, int> Score = new();
    public readonly GameScript Script;
    int nextId = 1;
    public int EndCalls;
    public float Time;

    public World(int players = 4, PlayerTeam? team = null)
    {
        Mock.Set(Game, "IsFirstUpdate", true);
        Mock.Set(Game, "AutoVictoryConditionEnabled", true);
        Mock.Set(Game, "AutoScoreConditionEnabled", true);
        Mock.Set(Game, "CameraArea", new Area(800, -500, -100, 800));
        Mock.Set(Game, "AllowedCameraModes", (CameraMode)7);
        Mock.Set(Game, "MapType", MapType.Versus);
        Mock.On(Game, "GetPlayers", _ => Players.ToArray());
        Mock.On(Game, "GetActiveUsers", _ => Users.Where(u => !u.IsRemoved).ToArray());
        Mock.On(Game, "GetObjects", _ => Objects.Concat(Players).Where(o => !o.IsRemoved).ToArray());
        Mock.On(Game, "GetObjectsByName", _ => Array.Empty<IObject>());
        Mock.On(Game, "GetObjectsByArea", a => Objects.Where(o => !o.IsRemoved && ((Area)a[0]).Intersects(o.GetAABB())).ToArray());
        Mock.On(Game, "CreateObject", a => MakeObject((string)a[0], a.Length > 1 ? (Vector2)a[1] : new Vector2()));
        Mock.On(Game, "CreatePlayer", a => MakePlayer(null, PlayerTeam.Independent, (Vector2)a[0]));
        Mock.On(Game, "ShowChatMessage", a => { Chat.Add((string)a[0]); return null; });
        Mock.On(Game, "SetGameOver", a => { EndCalls++; Mock.Set(Game, "IsGameOver", true); return null; });
        for (int i = 0; i < players; i++)
        {
            var user = new FakeUser();
            Mock.Set(user, "UserIdentifier", nextId++);
            Mock.Set(user, "IsHost", i == 0);
            Mock.Set(user, "IsBot", i != 0);
            Mock.Set(user, "IsUser", i == 0);
            Mock.Set(user, "Profile", new FakeProfile());
            Mock.Set(user, "Name", "Player" + i);
            Score[user.UserIdentifier] = 0;
            Mock.On(user, "IncreaseScore", _ => { Score[user.UserIdentifier]++; return null; });
            Mock.On(user, "SetPlayer", a => { Connect(user, (IPlayer)a[0]); return null; });
            var p = MakePlayer(user, team ?? PlayerTeam.Independent, new Vector2(i * 40, 0));
            Users.Add(user);
        }
        Script = new GameScript(Game);
    }
    public void InitCore()
    {
        // Old reference lacks Individual enum; initialize arena logic separately.
        Invoke("AlCaptureMain");
        Invoke("AlBuildRooms", 2048f, 256f);
        Field("alEnabled", true);
        Field("alOldAutoScore", true);
        Field("alOldAutoVictory", true);
        Mock.Set(Game, "AutoVictoryConditionEnabled", false);
        Mock.Set(Game, "AutoScoreConditionEnabled", false);
    }
    public object Invoke(string name, params object[] args)
    {
        try { return typeof(GameScript).GetMethod(name, BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance).Invoke(Script, args); }
        catch (TargetInvocationException e) { throw e.InnerException; }
    }
    public void Field(string name, object value) => typeof(GameScript).GetField(name, BindingFlags.NonPublic | BindingFlags.Instance).SetValue(Script, value);
    public T Field<T>(string name) => (T)typeof(GameScript).GetField(name, BindingFlags.NonPublic | BindingFlags.Instance).GetValue(Script);
    public void Tick(float ms = 16)
    {
        Time += ms;
        Mock.Set(Game, "TotalElapsedGameTime", Time);
        Invoke("AlUpdate", ms);
    }
    public void Command(int user, string text) => Invoke("AlMessage", new UserMessageCallbackArgs(Users[user], "/al " + text));
    public void KillMain(int user) { ((IPlayer)Mock.Get<IPlayer>(Users[user], "Original")).Kill(); Tick(); }
    public IPlayer Original(int user) => Mock.Get<IPlayer>(Users[user], "Original");
    public IPlayer Current(int user) => Users[user].GetPlayer();
    public int ArenaSeats => ((System.Collections.ICollection)typeof(GameScript).GetField("alSeats", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(Script)).Count;
    public int MainCount => ((System.Collections.ICollection)typeof(GameScript).GetField("alMain", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(Script)).Count;
    public IPlayer Tutor => Players.Last(p => p.Name == "AFTERLIFE TRAINER" && !p.IsRemoved);

    static void Connect(IUser user, IPlayer p)
    {
        IPlayer old = user.GetPlayer();
        if (old != null) Mock.Set(old, "User", null);
        if (p != null)
        {
            IUser prior = p.GetUser();
            if (prior != null) Mock.Set(prior, "Player", null);
            Mock.Set(p, "User", user);
            Mock.Set(p, "IsBot", user.IsBot);
        }
        Mock.Set(user, "Player", p);
    }
    IPlayer MakePlayer(IUser user, PlayerTeam team, Vector2 position)
    {
        var p = new FakePlayer();
        SetupObject(p, "Fighter", position);
        Mock.Set(p, "Team", team);
        Mock.Set(p, "IsInputEnabled", true);
        Mock.Set(p, "BotBehaviorActive", user?.IsBot ?? true);
        Mock.Set(p, "NametagVisible", true);
        Mock.Set(p, "CameraSecondaryFocusMode", CameraFocusMode.Focus);
        Mock.Set(p, "Modifiers", new PlayerModifiers(true));
        Mock.On(p, "SetUser", a =>
        {
            IUser old = p.GetUser();
            if (old != null && old.GetPlayer() == p) Mock.Set(old, "Player", null);
            Mock.Set(p, "User", null);
            if (a[0] != null) Connect((IUser)a[0], p);
            return null;
        });
        Mock.On(p, "Kill", _ => { Mock.Set(p, "IsDead", true); return null; });
        Mock.On(p, "SetInputEnabled", a => { Mock.Set(p, "IsInputEnabled", a[0]); return null; });
        Mock.On(p, "SetBotName", a => { Mock.Set(p, "Name", a[0]); return true; });
        Players.Add(p);
        if (user != null) { Connect(user, p); Mock.Set(user, "Original", p); }
        return p;
    }
    IObject MakeObject(string name, Vector2 position)
    {
        IObject o = name == "Text" ? new FakeObjectText() : new FakeObject();
        SetupObject(o, name, position);
        Objects.Add(o);
        return o;
    }
    void SetupObject(IObject o, string name, Vector2 position)
    {
        Mock.Set(o, "UniqueID", nextId++);
        Mock.Set(o, "Name", name);
        Mock.Set(o, "WorldPosition", position);
        Mock.Set(o, "BaseSize", new Point(8, 8));
        Mock.Set(o, "SizeFactor", new Point(1, 1));
        Mock.Set(o, "LinearVelocity", new Vector2());
        Mock.On(o, "Remove", _ => { Mock.Set(o, "IsRemoved", true); return null; });
        Mock.On(o, "GetAABB", _ =>
        {
            var pos = o.GetWorldPosition(); var size = o.GetSizeFactor();
            return new Area(pos.Y + size.Y * 4, pos.X - size.X * 4, pos.Y - size.Y * 4, pos.X + size.X * 4);
        });
    }
}

static class Program
{
    static int passed;
    static void Check(bool condition, string message) { if (!condition) throw new Exception(message); }
    static void Test(string name, Action fn) { fn(); passed++; Console.WriteLine("PASS " + name); }
    static World Ready(int n = 4) { var w = new World(n); w.InitCore(); return w; }
    public static void Main()
    {
        Test("living user cannot enter or replace main body", () => { var w=Ready();var p=w.Current(0);w.Command(0,"join");Check(w.Current(0)==p&&w.ArenaSeats==0,"living hijacked"); });
        Test("dead user joins solo trainer; ghosts hidden from tags and bot scans", () => { var w=Ready();w.KillMain(0);w.Command(0,"join");var p=w.Current(0);Check(p!=w.Original(0)&&w.ArenaSeats==1,"no arena");Check(!p.GetNametagVisible()&&!p.IsValidBotEliminateTarget&&p.GetCameraSecondaryFocusMode()==CameraFocusMode.Ignore,"ghost leaked");w.Tick();Check(w.MainCount==4,"ghost registered as main"); });
        Test("two dead users share room; tutor removed; original death stays final", () => { var w=Ready(5);w.KillMain(0);w.Command(0,"join");var tutor=w.Tutor;w.KillMain(1);w.Command(1,"join");Check(w.ArenaSeats==2&&tutor.IsRemoved,"pairing failed");Check(w.Original(0).IsDead&&w.Original(1).IsDead,"main revived"); });
        Test("duel death respawns both fighters without main wins", () => { var w=Ready(5);w.KillMain(0);w.Command(0,"join");w.KillMain(1);w.Command(1,"join");var p=w.Current(0);p.Kill();w.Tick();w.Tick(1500);Check(w.Current(0)!=p&&!w.Current(0).IsDead,"no rematch");Check(w.Score.Values.Sum()==0&&w.EndCalls==0,"training affected main score"); });
        Test("watch restores original corpse and removes arena body", () => { var w=Ready();w.KillMain(0);w.Command(0,"join");var p=w.Current(0);w.Command(0,"watch");w.Tick();Check(w.Current(0)==w.Original(0)&&p.IsRemoved&&w.ArenaSeats==0,"watch failed"); });
        Test("watch works after original corpse was gibbed", () => { var w=Ready();w.KillMain(0);w.Command(0,"join");w.Original(0).Remove();w.Command(0,"watch");w.Tick();Check(w.Current(0)==null&&w.ArenaSeats==0,"gibbed watch failed"); });
        Test("simultaneous main deaths are draw despite living training fighters", () => { var w=Ready();w.KillMain(0);w.Command(0,"join");for(int i=1;i<4;i++)w.Original(i).Kill();w.Tick();w.Tick(1900);Check(w.EndCalls==1&&w.Score.Values.Sum()==0,"draw wrong");Check(w.PlayersGhostsRemoved(),"fighters survived finish"); });
        Test("independent main winner scores exactly once and training never scores", () => { var w=Ready();w.KillMain(0);w.Command(0,"join");w.Original(1).Kill();w.Original(2).Kill();w.Tick();w.Tick(1900);w.Tick();w.Tick();Check(w.EndCalls==1&&w.Score[w.Users[3].UserIdentifier]==1&&w.Score.Values.Sum()==1,"duplicate/wrong win"); });
        Test("team victory includes dead teammates, ignores arena team changes", () => { var w=Ready();w.Original(0).SetTeam(PlayerTeam.Team1);w.Original(1).SetTeam(PlayerTeam.Team1);w.Original(2).SetTeam(PlayerTeam.Team2);w.Original(3).SetTeam(PlayerTeam.Team2);w.Tick();w.KillMain(0);w.Command(0,"join");w.Original(2).Kill();w.Original(3).Kill();w.Tick();w.Tick(1900);Check(w.Score[w.Users[0].UserIdentifier]==1&&w.Score[w.Users[1].UserIdentifier]==1&&w.Score.Values.Sum()==2,"team score wrong"); });
        Test("two independent players never count as a team", () => { var w=Ready(3);w.KillMain(0);w.Tick(10000);Check(w.EndCalls==0,"FFA ended with two survivors"); });
        Test("last winner dying during result delay turns victory into draw", () => { var w=Ready(3);w.Original(0).Kill();w.Original(1).Kill();w.Tick();w.Tick(1000);w.Original(2).Kill();w.Tick();w.Tick(900);Check(w.EndCalls==0,"new draw timer skipped");w.Tick(1000);Check(w.EndCalls==1&&w.Score.Values.Sum()==0,"not a draw"); });
        Test("disconnect removes arena occupant without reviving or blocking", () => { var w=Ready(5);w.KillMain(0);w.Command(0,"join");var p=w.Current(0);Mock.Set(w.Users[0],"IsRemoved",true);w.Tick();Check(p.IsRemoved&&w.ArenaSeats==0,"disconnect leaked"); });
        Test("escapes are removed and cannot become main participants", () => { var w=Ready();w.KillMain(0);w.Command(0,"join");var p=w.Current(0);p.SetWorldPosition(new Vector2(0,0));w.Tick();Check(p.IsRemoved&&w.MainCount==4,"escaped"); });
        Test("only host may freeze bots or disable extension", () => { var w=Ready();w.Command(1,"test");w.Command(1,"off");Check(w.Field<bool>("alEnabled")&&!w.Original(1).IsDead&&w.ArenaSeats==0,"host gate failed"); });
        Test("host test enters Afterlife; resume restores bots' input and AI", () => { var w=Ready();w.Command(0,"test");Check(w.Original(0).IsDead&&w.ArenaSeats==1&&!w.Original(1).IsInputEnabled,"test failed");w.Command(0,"resume");Check(w.Original(1).IsInputEnabled&&w.Original(1).GetBotBehaviorActive(),"resume failed"); });
        Test("shutdown clears training bodies and unfreezes main bots", () => { var w=Ready();w.Command(0,"test");w.Script.OnShutdown();Check(w.PlayersGhostsRemoved()&&w.Original(1).IsInputEnabled,"shutdown leaked"); });
        Test("ordinary cleanup never deletes a main-map object", () => { var w=Ready();var mainProp=new FakeObject();Mock.Set(mainProp,"UniqueID",9999);Mock.Set(mainProp,"WorldPosition",new Vector2(0,0));Mock.On(mainProp,"GetAABB",_=>new Area(20,-20,-20,20));w.Objects.Add(mainProp);w.Tick(1200);Check(!mainProp.IsRemoved,"main prop deleted"); });
        Test("one eliminated user cannot get a new main life through arena respawns", () => { var w=Ready();w.KillMain(0);w.Command(0,"join");w.Tick();Check(w.MainCount==4,"arena became main"); });
        Test("repeated join does not duplicate seats or fighters", () => { var w=Ready();w.KillMain(0);w.Command(0,"join");var p=w.Current(0);w.Command(0,"join");Check(w.ArenaSeats==1&&w.Current(0)==p,"duplicate join"); });
        Test("forced gameover with opposing main sides grants no ghost score", () => { var w=Ready();w.KillMain(0);w.Command(0,"join");Mock.Set(w.Game,"IsGameOver",true);w.Tick();Check(w.Score.Values.Sum()==0&&w.PlayersGhostsRemoved(),"external finish wrong"); });
        Test("16-user match supports fourteen eliminated users while two remain alive", () => { var w=Ready(16);for(int i=0;i<14;i++){w.KillMain(i);w.Command(i,"join");}Check(w.ArenaSeats==14&&w.MainCount==16&&w.EndCalls==0,"capacity failure");Check(w.Objects.Count<256,"unbounded arena geometry"); });
        Test("unsupported map fails before changing victory or creating arena", () => { var w=new World();Mock.Set(w.Game,"MapType",MapType.Campaign);w.Script.AfterStartup();Check(w.Game.AutoVictoryConditionEnabled&&w.Objects.Count==0,"unsupported map mutated"); });
        Test("midround activation never changes camera or creates arena", () => { var w=new World();Mock.Set(w.Game,"IsFirstUpdate",false);w.Script.AfterStartup();Check(w.Objects.Count==0&&w.Game.AutoVictoryConditionEnabled,"midround mutated"); });
        Test("single-word afterlife and watch commands work", () => { var w=Ready();w.KillMain(0);w.Invoke("AlMessage",new UserMessageCallbackArgs(w.Users[0],"/afterlife"));Check(w.ArenaSeats==1,"simple join failed");w.Invoke("AlMessage",new UserMessageCallbackArgs(w.Users[0],"/watch"));w.Tick();Check(w.ArenaSeats==0,"simple watch failed"); });
        Test("quiet suppresses welcome death and ordinary script messages", () => { var w=Ready();w.Invoke("AlMessage",new UserMessageCallbackArgs(w.Users[0],"/quiet"));int n=w.Chat.Count;w.KillMain(0);w.Invoke("AlAnnounce","test announcement");Check(w.Chat.Count==n,"quiet leaked messages"); });
        Test("guide can be requested while quiet without re-enabling notifications", () => { var w=Ready();w.Invoke("AlMessage",new UserMessageCallbackArgs(w.Users[0],"/quiet"));int n=w.Chat.Count;w.Invoke("AlMessage",new UserMessageCallbackArgs(w.Users[0],"/guide"));Check(w.Chat.Count==n+1,"guide hidden");w.Invoke("AlAnnounce","hidden");Check(w.Chat.Count==n+1,"guide unmuted user"); });
        Test("welcome guide is shown once rather than every update", () => { var w=Ready();w.Tick();int n=w.Chat.Count;w.Tick();w.Tick();Check(n==1&&w.Chat.Count==n,"welcome spam"); });
        Console.WriteLine($"{passed} behavior tests passed. Physics / current game DLL / online camera still require game smoke test.");
    }
    static bool PlayersGhostsRemoved(this World w) => w.Players.Where(p=>!w.Users.Any(u=>w.Original(w.Users.IndexOf(u))==p)).All(p=>p.IsRemoved);
}
