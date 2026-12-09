// afterlife. Members only: SFD wraps this file in GameScript.
// Host extension; ordinary Versus maps only. See README.ru.md before hosting.

private const float AL_RESPAWN_MS = 1400f;
private const float AL_RESULT_MS = 1800f;
private const float AL_ROOM_WIDTH = 384f;
private const float AL_ROOM_HEIGHT = 192f;
private const int AL_ROOM_COUNT = 8;
private const string AL_PREFIX = "[afterlife] ";
private readonly System.Collections.Generic.List<AlCamera> alCameras = new System.Collections.Generic.List<AlCamera>();
private sealed class AlCamera
{
    public IObjectCameraAreaTrigger Trigger;
    public Vector2 Position;
    public Point Size;
    public CameraAreaMode Mode;
    public IObject Primary;
    public IObject[] Secondary, Info;
}
private readonly System.Collections.Generic.HashSet<int> alQuiet = new System.Collections.Generic.HashSet<int>();
private readonly System.Collections.Generic.HashSet<int> alWelcomed = new System.Collections.Generic.HashSet<int>();
private readonly System.Collections.Generic.List<AlEntrant> alMain = new System.Collections.Generic.List<AlEntrant>();
private readonly System.Collections.Generic.List<AlSeat> alSeats = new System.Collections.Generic.List<AlSeat>();
private readonly System.Collections.Generic.List<IObject> alObjects = new System.Collections.Generic.List<IObject>();
private readonly System.Collections.Generic.List<AlFrozen> alFrozen = new System.Collections.Generic.List<AlFrozen>();
private readonly System.Collections.Generic.List<IPlayer> alBodies = new System.Collections.Generic.List<IPlayer>();
private readonly System.Collections.Generic.List<AlRoom> alRooms = new System.Collections.Generic.List<AlRoom>();
private bool alEnabled, alChangedWorld, alEnding, alStopped, alScoreAwarded;
private bool alOldAutoVictory, alOldAutoScore;
private bool alBotJoin;
private Area alOldCamera;
private CameraMode alOldModes;
private float alOutcomeSince = -1f, alLastSweep;
private string alOutcomeKey = "", alLastError = "";

private sealed class AlEntrant
{
    public IPlayer Original;
    public IUser User;
    public PlayerTeam Team;
    public bool Dead;
}
private sealed class AlSeat
{
    public IUser User;
    public AlEntrant Main;
    public IProfile Profile;
    public IPlayer Body;
    public AlRoom Room;
    public int Wins;
    public float NextSpawn;
    public bool Leaving;
}
private sealed class AlRoom
{
    public int Index;
    public Area Inside;
    public IObjectText Label;
    public IPlayer Tutor;
    public float ResetAt = -1f;
    public bool HadPair;
    public string Result = "";
}
private sealed class AlFrozen
{
    public IPlayer Player;
    public bool AI;
    public bool Input;
}

public void OnStartup()
{
    Game.Events.StartUpdateCallback(AlUpdate, 0);
    Game.Events.StartUserMessageCallback(AlMessage);
    Game.Events.StartPlayerKeyInputCallback(AlInput);
}

public void AfterStartup()
{
    try
    {
        AlWelcomeAll();
        // Starting a script mid-round must never move a living player's camera.
        if (!Game.IsFirstUpdate)
        {
            AlAnnounce("Loaded. Start a NEW round to activate. /guide");
            return;
        }
        AlInitialize();
    }
    catch (System.Exception ex) { AlFail(ex); }
}

private void AlInitialize()
{
    if (Game.GetMapType() != MapType.Versus || !Game.AutoVictoryConditionEnabled)
    {
        AlAnnounce("Inactive: use a normal Versus map without a custom victory script.");
        return;
    }
    CameraMode individual;
    if (!System.Enum.TryParse<CameraMode>("Individual", true, out individual))
    {
        AlAnnounce("Inactive: this API has no Individual camera mode. /diag");
        return;
    }
    alOldCamera = Game.GetCameraArea();
    alOldModes = Game.GetAllowedCameraModes();
    alOldAutoVictory = Game.AutoVictoryConditionEnabled;
    alOldAutoScore = Game.AutoScoreConditionEnabled;
    // Arena starts beyond ALL existing map objects, not just camera bounds.
    float right = alOldCamera.Right;
    foreach (IObject obj in Game.GetObjects<IObject>())
    {
        if (obj == null || obj.IsRemoved) continue;
        Area a = obj.GetAABB();
        if (a.Right > right) right = a.Right;
    }
    float left = (float)System.Math.Ceiling((right + 1024f) / 8f) * 8f;
    float bottom = System.Math.Max(alOldCamera.Bottom, Game.GetWorldBottom() + 256f);
    if (left + 4f * (AL_ROOM_WIDTH + 128f) > 16000f || bottom + 2f * (AL_ROOM_HEIGHT + 128f) > 16000f)
    {
        AlAnnounce("Inactive: not enough safe world space for the arena.");
        return;
    }
    AlCaptureMain();
    if (alMain.Count < 2)
    {
        AlAnnounce("Inactive: add at least two Versus participants and restart the round.");
        return;
    }
    // Mark before mutating so partial startup can always restore the map.
    alChangedWorld = true;
    AlBuildRooms(left, bottom);
    Area expanded = new Area(
        System.Math.Max(alOldCamera.Top, bottom + 2f * (AL_ROOM_HEIGHT + 128f)),
        alOldCamera.Left, alOldCamera.Bottom,
        left + 4f * (AL_ROOM_WIDTH + 128f));
    AlExpandMapCameras(expanded);
    Game.SetCameraArea(expanded);
    // Do this only before FIGHT, never when somebody dies or joins afterlife.
    Game.SetAllowedCameraModes(individual);
    Game.SetCurrentCameraMode(individual);
    Game.AutoVictoryConditionEnabled = false;
    Game.AutoScoreConditionEnabled = false;
    alEnabled = true;
    AlAnnounce("ready. /afterlife | /watch | /quiet");
}

private void AlExpandMapCameras(Area expanded)
{
    foreach (IObject obj in Game.GetObjectsByName("CameraAreaTrigger"))
    {
        IObjectCameraAreaTrigger trigger = obj as IObjectCameraAreaTrigger;
        if (trigger == null || trigger.IsRemoved) continue;
        alCameras.Add(new AlCamera { Trigger = trigger, Position = trigger.GetWorldPosition(),
            Size = trigger.GetSizeFactor(), Mode = trigger.GetCameraAreaMode(),
            Primary = trigger.GetCameraPrimaryTarget(), Secondary = trigger.GetCameraSecondaryTargets(),
            Info = trigger.GetCameraInfoTargets() });
        Point tile = trigger.GetBaseSize();
        if (tile.X <= 0 || tile.Y <= 0) throw new System.InvalidOperationException("Invalid map camera size.");
        Area desired = Area.Union(expanded, trigger.GetAABB());
        trigger.SetSizeFactor(new Point((int)System.Math.Ceiling(desired.Width / tile.X),
            (int)System.Math.Ceiling(desired.Height / tile.Y)));
        Area box = trigger.GetAABB();
        trigger.SetWorldPosition(trigger.GetWorldPosition() + desired.Center - box.Center);
        if (!trigger.GetAABB().Contains(expanded)) throw new System.InvalidOperationException("Map camera could not be expanded.");
        trigger.SetCameraAreaMode(CameraAreaMode.UserPreference);
        trigger.SetCameraPrimaryTarget(null);
        trigger.SetCameraSecondaryTargets(new IObject[0]);
        trigger.SetCameraInfoTargets(new IObject[0]);
    }
}

private void AlRestoreMapCameras()
{
    foreach (AlCamera saved in alCameras)
    {
        IObjectCameraAreaTrigger trigger = saved.Trigger;
        if (trigger == null || trigger.IsRemoved) continue;
        trigger.SetSizeFactor(saved.Size);
        trigger.SetWorldPosition(saved.Position);
        trigger.SetCameraAreaMode(saved.Mode);
        trigger.SetCameraPrimaryTarget(saved.Primary);
        trigger.SetCameraSecondaryTargets(saved.Secondary);
        trigger.SetCameraInfoTargets(saved.Info);
    }
    alCameras.Clear();
}

private void AlCaptureMain()
{
    foreach (IPlayer p in Game.GetPlayers())
    {
        if (p == null || p.IsRemoved || p.IsDead || AlIsOurBody(p)) continue;
        bool known = false;
        foreach (AlEntrant e in alMain) if (e.Original.UniqueID == p.UniqueID) { known = true; break; }
        if (known) continue;
        IUser user = p.GetUser();
        // Do not turn another script's respawn into a fresh main life.
        if (user != null && AlMainForUser(user.UserIdentifier) != null) continue;
        alMain.Add(new AlEntrant { Original = p, User = user, Team = p.GetTeam() });
    }
}

private void AlBuildRooms(float left, float bottom)
{
    for (int i = 0; i < AL_ROOM_COUNT; ++i)
    {
        float x = left + (i % 4) * (AL_ROOM_WIDTH + 128f);
        float y = bottom + (i / 4) * (AL_ROOM_HEIGHT + 128f);
        AlRoom r = new AlRoom { Index = i, Inside = new Area(y + AL_ROOM_HEIGHT, x, y, x + AL_ROOM_WIDTH) };
        alRooms.Add(r);
        // Four sealed, static barriers. Actual AABBs determine placement.
        AlWall(new Area(y, x - 24f, y - 24f, x + AL_ROOM_WIDTH + 24f));
        AlWall(new Area(y + AL_ROOM_HEIGHT + 24f, x - 24f, y + AL_ROOM_HEIGHT, x + AL_ROOM_WIDTH + 24f));
        AlWall(new Area(y + AL_ROOM_HEIGHT, x - 24f, y, x));
        AlWall(new Area(y + AL_ROOM_HEIGHT, x + AL_ROOM_WIDTH, y, x + AL_ROOM_WIDTH + 24f));
        AlDecorateFloor(r);
        // Noninteractive decoration is allowed to be absent on older maps.
        IObjectText label = Game.CreateObject("Text", new Vector2(x + AL_ROOM_WIDTH / 2f, y + AL_ROOM_HEIGHT - 32f)) as IObjectText;
        if (label != null)
        {
            alObjects.Add(label);
            label.SetTextAlignment(TextAlignment.Middle);
            label.SetTextScale(1f);
            label.SetTextColor(new Color(235, 235, 235));
            label.SetText("afterlife // " + (i + 1));
            r.Label = label;
        }
    }
}

private void AlDecorateFloor(AlRoom room)
{
    // Visible trim is separate from the indestructible collision barrier.
    IObject trim = Game.CreateObject("MetalPlat01A", room.Inside.BottomLeft);
    if (trim == null) return;
    alObjects.Add(trim);
    Point tile = trim.GetBaseSize();
    if (tile.X > 0) trim.SetSizeFactor(new Point((int)System.Math.Ceiling(AL_ROOM_WIDTH / tile.X), 1));
    trim.SetBodyType(BodyType.Static);
    Area box = trim.GetAABB();
    trim.SetWorldPosition(trim.GetWorldPosition() + new Vector2(room.Inside.Center.X - box.Center.X, room.Inside.Bottom - box.Top));
    CollisionFilter filter = trim.GetCollisionFilter();
    filter.MaskBits = 0;
    filter.CategoryBits = 0;
    filter.ProjectileHit = false;
    filter.AbsorbProjectile = false;
    filter.BlockMelee = false;
    trim.SetCollisionFilter(filter);
}

private void AlWall(Area desired)
{
    IObject wall = Game.CreateObject("InvisibleBlockSmall", desired.Center);
    if (wall == null) throw new System.InvalidOperationException("Arena block unavailable.");
    alObjects.Add(wall);
    Point tile = wall.GetBaseSize();
    if (tile.X <= 0 || tile.Y <= 0) throw new System.InvalidOperationException("Invalid arena block size.");
    wall.SetSizeFactor(new Point((int)System.Math.Ceiling(desired.Width / tile.X), (int)System.Math.Ceiling(desired.Height / tile.Y)));
    wall.SetBodyType(BodyType.Static);
    Area box = wall.GetAABB();
    wall.SetWorldPosition(wall.GetWorldPosition() + desired.Center - box.Center);
    CollisionFilter filter = wall.GetCollisionFilter();
    filter.BlockMelee = true;
    filter.ProjectileHit = true;
    filter.AbsorbProjectile = true;
    filter.BlockExplosions = true;
    filter.BlockFire = true;
    wall.SetCollisionFilter(filter);
    // Invisible blocks have no destructible health; don't substitute props.
    if (wall.Destructable) throw new System.InvalidOperationException("Arena barrier unexpectedly destructible.");
    box = wall.GetAABB();
    if (box.Width + 0.1f < desired.Width || box.Height + 0.1f < desired.Height)
        throw new System.InvalidOperationException("Arena block could not be resized.");
}

private void AlUpdate(float elapsed)
{
    if (alStopped) return;
    try
    {
        AlWelcomeAll();
        if (!alEnabled) return;
        if (Game.IsGameOver)
        {
            AlAwardExternalFinish();
            AlRemoveFighters();
            AlUnfreeze();
            alEnding = true;
            return;
        }
        if (alEnding) return;
        AlCaptureMain();
        foreach (AlEntrant e in alMain)
        {
            if (e.Dead) continue;
            if (e.Original == null || e.Original.IsRemoved || e.Original.IsDead || (e.User != null && e.User.IsRemoved))
            {
                e.Dead = true;
                if (e.User != null && !e.User.IsRemoved && !e.User.IsBot)
                    AlTell(e.User, "dead? /afterlife to play. /quiet to hide tips.");
            }
            // Team changes in the main game are respected; arena teams never are.
            else e.Team = e.Original.GetTeam();
        }
        // Settle the main result BEFORE respawns / tutoring / matchmaking.
        if (AlCheckOutcome()) return;
        for (int i = alSeats.Count - 1; i >= 0; --i)
        {
            AlSeat s = alSeats[i];
            if (s.Leaving || s.User.IsRemoved) { AlLeave(s); continue; }
            if (AlAlive(s.Body) && !s.Room.Inside.Contains(s.Body.GetWorldPosition()))
            {
                // Never teleport a training fighter through the main arena.
                AlRemoveBody(s.Body); s.Body = null; s.NextSpawn = Game.TotalElapsedGameTime + AL_RESPAWN_MS;
            }
        }
        if (alBotJoin)
        {
            foreach (AlEntrant e in alMain)
                if (e.Dead && e.User != null && e.User.IsBot && !e.User.IsRemoved && AlSeatForUser(e.User.UserIdentifier) == null)
                    AlJoin(e.User);
        }
        foreach (AlRoom room in alRooms) AlUpdateRoom(room);
        if (Game.TotalElapsedGameTime - alLastSweep >= 1000f)
        {
            alLastSweep = Game.TotalElapsedGameTime;
            AlSweepOwnedRooms();
        }
        AlDrawRooms();
    }
    catch (System.Exception ex) { AlFail(ex); }
}

private bool AlCheckOutcome()
{
    System.Collections.Generic.List<AlEntrant> alive = AlLivingMain();
    string key = AlOutcome(alive);
    if (key == "") { alOutcomeKey = ""; alOutcomeSince = -1f; return false; }
    if (key != alOutcomeKey) { alOutcomeKey = key; alOutcomeSince = Game.TotalElapsedGameTime; }
    // Allows explosions/falling bodies to resolve; a changed winner restarts delay.
    if (Game.TotalElapsedGameTime - alOutcomeSince < AL_RESULT_MS) return false;
    alEnding = true;
    AlUnfreeze();
    AlRemoveFighters();
    AlAward(alive);
    string text = alive.Count == 0 ? "DRAW" : alive[0].Team == PlayerTeam.Independent
        ? alive[0].Original.Name + " WINS" : alive[0].Team.ToString() + " WINS";
    Game.SetGameOver(text);
    return true;
}

private System.Collections.Generic.List<AlEntrant> AlLivingMain()
{
    System.Collections.Generic.List<AlEntrant> alive = new System.Collections.Generic.List<AlEntrant>();
    foreach (AlEntrant e in alMain)
        if (!e.Dead && AlAlive(e.Original) && (e.User == null || !e.User.IsRemoved)) alive.Add(e);
    return alive;
}

private string AlOutcome(System.Collections.Generic.List<AlEntrant> alive)
{
    if (alive.Count == 0) return "draw";
    if (alive.Count == 1) return "player:" + alive[0].Original.UniqueID;
    PlayerTeam team = alive[0].Team;
    if (team == PlayerTeam.Independent) return "";
    foreach (AlEntrant e in alive) if (e.Team != team) return "";
    return "team:" + (int)team;
}

private void AlAward(System.Collections.Generic.List<AlEntrant> alive)
{
    if (alScoreAwarded) return;
    alScoreAwarded = true;
    if (alive.Count == 0) return;
    PlayerTeam team = alive[0].Team;
    System.Collections.Generic.HashSet<int> awarded = new System.Collections.Generic.HashSet<int>();
    foreach (AlEntrant e in alMain)
    {
        bool won = team == PlayerTeam.Independent ? e == alive[0] : e.Team == team;
        if (won && e.User != null && !e.User.IsRemoved && awarded.Add(e.User.UserIdentifier)) e.User.IncreaseScore();
    }
}

private void AlAwardExternalFinish()
{
    if (alScoreAwarded || alEnding) return;
    System.Collections.Generic.List<AlEntrant> alive = AlLivingMain();
    // A forced /gameover with multiple opposing sides is a draw, not arena victory.
    if (AlOutcome(alive) != "") AlAward(alive);
    else alScoreAwarded = true;
}

private void AlJoin(IUser user)
{
    if (!alEnabled || alEnding || Game.IsGameOver || user == null || user.IsRemoved) return;
    AlEntrant e = AlMainForUser(user.UserIdentifier);
    if (e == null || !e.Dead) { AlTell(user, "Only eliminated main-round players can join. Stay alive for now."); return; }
    if (AlSeatForUser(user.UserIdentifier) != null) { AlTell(user, "Already here. /watch leaves."); return; }
    AlRoom chosen = null;
    // Pair waiting people first; a lobby bot never displaces a person.
    foreach (AlRoom r in alRooms)
    {
        System.Collections.Generic.List<AlSeat> seats = AlRoomSeats(r);
        if (seats.Count == 1) { chosen = r; break; }
        if (seats.Count == 0 && chosen == null) chosen = r;
    }
    if (chosen == null) { AlTell(user, "All rooms are occupied. Try again after someone leaves."); return; }
    AlSeat seat = new AlSeat { User = user, Main = e, Profile = user.GetProfile(), Room = chosen, NextSpawn = Game.TotalElapsedGameTime };
    alSeats.Add(seat);
    AlResetRoom(chosen);
    AlTell(user, "afterlife: /watch or BLOCK + JUMP to spectate. Weapons: /fists /pipe /katana.");
}

private void AlUpdateRoom(AlRoom room)
{
    System.Collections.Generic.List<AlSeat> seats = AlRoomSeats(room);
    if (seats.Count == 0) { AlRemoveTutor(room); room.HadPair = false; room.ResetAt = -1f; return; }
    if (room.ResetAt >= 0f)
    {
        if (Game.TotalElapsedGameTime >= room.ResetAt) AlResetRoom(room);
        return;
    }
    if (!room.HadPair) { AlResetRoom(room); return; }
    IPlayer a = seats[0].Body;
    IPlayer b = seats.Count > 1 ? seats[1].Body : room.Tutor;
    bool aAlive = AlAlive(a), bAlive = AlAlive(b);
    if (aAlive && bAlive)
    {
        // Both bot users and the solo trainer are restricted to their opponent.
        if (seats[0].User.IsBot) a.SetForcedBotTarget(b);
        if (seats.Count > 1 && seats[1].User.IsBot) b.SetForcedBotTarget(a);
        if (seats.Count == 1) b.SetForcedBotTarget(a);
        if (!room.Inside.Contains(b.GetWorldPosition())) { AlRemoveBody(b); }
        return;
    }
    string result = "DOUBLE KO";
    if (aAlive) { seats[0].Wins++; result = "LEFT WINS"; }
    else if (bAlive) { if (seats.Count > 1) seats[1].Wins++; result = "RIGHT WINS"; }
    room.Result = result;
    room.ResetAt = Game.TotalElapsedGameTime + AL_RESPAWN_MS;
    if (aAlive) a.SetInputEnabled(false);
    if (bAlive) b.SetInputEnabled(false);
}

private void AlResetRoom(AlRoom room)
{
    System.Collections.Generic.List<AlSeat> seats = AlRoomSeats(room);
    AlRemoveTutor(room);
    foreach (AlSeat s in seats) { AlRemoveBody(s.Body); s.Body = null; }
    room.HadPair = false; room.ResetAt = -1f; room.Result = "";
    if (seats.Count == 0) return;
    seats[0].Body = AlSpawn(seats[0], room, false);
    if (seats.Count > 1) seats[1].Body = AlSpawn(seats[1], room, true);
    else
    {
        room.Tutor = AlCreateFighter(room, true);
        room.Tutor.SetBotName("afterlife TRAINER");
        room.Tutor.SetProfile(seats[0].Profile);
        AlSetAI(room.Tutor);
    }
    room.HadPair = true;
}

private IPlayer AlSpawn(AlSeat seat, AlRoom room, bool right)
{
    IPlayer p = AlCreateFighter(room, right);
    p.SetProfile(seat.Profile);
    p.SetUser(seat.User, false);
    p.SetTeam(PlayerTeam.Independent);
    p.SetNametagVisible(false);
    p.SetStatusBarsVisible(false);
    p.SetCameraSecondaryFocusMode(CameraFocusMode.Ignore);
    p.SetValidBotEliminateTarget(false);
    if (seat.User.IsBot) AlSetAI(p);
    return p;
}

private IPlayer AlCreateFighter(AlRoom room, bool right)
{
    IPlayer p = Game.CreatePlayer(new Vector2(room.Inside.Left + (right ? AL_ROOM_WIDTH - 88f : 88f), room.Inside.Bottom + 8f));
    if (p == null) throw new System.InvalidOperationException("Could not spawn arena fighter.");
    alBodies.Add(p);
    p.SetTeam(PlayerTeam.Independent);
    p.SetFaceDirection(right ? -1 : 1);
    p.SetCameraSecondaryFocusMode(CameraFocusMode.Ignore);
    p.SetNametagVisible(false);
    p.SetStatusBarsVisible(false);
    p.SetValidBotEliminateTarget(false);
    PlayerModifiers m = p.GetModifiers();
    m.MaxHealth = 100; m.CurrentHealth = 100f;
    m.InfiniteAmmo = 0;
    // No explosives, ranged weapons or global slowmotion are spawned.
    p.SetModifiers(m);
    p.GiveWeaponItem(WeaponItem.PIPE);
    return p;
}

private void AlSetAI(IPlayer p)
{
    BotBehaviorSet ai = BotBehaviorSet.GetBotBehaviorPredefinedSet(PredefinedAIType.BotB);
    ai.NavigationMode = BotBehaviorNavigationMode.PlainGround;
    ai.SearchForItems = false;
    ai.AttackDeadEnemies = false;
    ai.RangedWeaponUsage = false;
    p.SetBotBehaviorSet(ai);
    p.SetBotBehaviorActive(true);
}

private void AlLeave(AlSeat seat)
{
    AlRoom room = seat.Room;
    // Reattach the original corpse for native spectating where it still exists.
    if (!seat.User.IsRemoved)
        seat.User.SetPlayer(seat.Main.Original != null && !seat.Main.Original.IsRemoved ? seat.Main.Original : null, false);
    AlRemoveBody(seat.Body);
    alSeats.Remove(seat);
    AlResetRoom(room);
}

private void AlInput(IPlayer player, VirtualKeyInfo[] keys)
{
    if (!alEnabled || alEnding || player == null) return;
    foreach (AlSeat seat in alSeats)
    {
        if (seat.Body == null || seat.Body.UniqueID != player.UniqueID || seat.User.IsBot) continue;
        foreach (VirtualKeyInfo key in keys)
            if (key.Key == VirtualKey.JUMP && key.Event == VirtualKeyEvent.Pressed && player.KeyPressed(VirtualKey.BLOCK))
                seat.Leaving = true; // Remove on the next update, outside input callback.
        return;
    }
}

private void AlMessage(UserMessageCallbackArgs args)
{
    if (args == null || args.User == null || !args.IsCommand) return;
    try
    {
        IUser user = args.User;
        string command = (args.CommandArguments ?? "").Trim().ToLowerInvariant();
        switch (args.Command)
        {
            case "AL": case "afterlife": break;
            case "WATCH": command = "watch"; break;
            case "GUIDE": command = "help"; break;
            case "DIAG": command = "diag"; break;
            case "TESTLIFE": command = "test"; break;
            case "RESUME": command = "resume"; break;
            case "FISTS": case "PIPE": case "KATANA": command = "weapon " + args.Command.ToLowerInvariant(); break;
            case "QUIET":
                bool quiet = !AlIsQuiet(user);
                if (quiet) alQuiet.Add(user.UserIdentifier); else alQuiet.Remove(user.UserIdentifier);
                if (Game.SessionStorage != null) Game.SessionStorage.SetItem("quiet_" + user.UserIdentifier, quiet);
                AlTell(user, quiet ? "Tips off. /quiet turns them on; /guide shows help." : "Tips on.", true);
                return;
            default: return;
        }
        if (command == "help" || command == "?")
        {
            AlGuide(user, true);
            return;
        }
        if (command == "diag") { AlTell(user, "Map=" + Game.GetMapType() + "; active=" + alEnabled + "; cameras=" + string.Join(",", System.Enum.GetNames(typeof(CameraMode))) + "; error=" + alLastError); return; }
        if (command == "status") { AlTell(user, "Main alive=" + AlLivingMain().Count + "; afterlife=" + alSeats.Count + "; active=" + alEnabled + "; end pending=" + (alOutcomeSince >= 0f)); return; }
        if (!alEnabled) { AlTell(user, "Inactive. Start a NEW normal Versus round. /diag"); return; }
        if (command == "off" || command == "test" || command == "resume" || command.StartsWith("bots "))
        {
            if (!user.IsHost) { AlTell(user, "Host only."); return; }
            if (command == "off") { AlStop(); AlAnnounce("Disabled for this round. /stopscript afterlife to unload."); return; }
            if (command == "test") { AlBotTest(user); return; }
            if (command == "resume") { AlUnfreeze(); AlTell(user, "Main bots resumed."); return; }
            alBotJoin = command == "bots on";
            AlTell(user, "Dead lobby bots auto-join: " + alBotJoin);
            return;
        }
        if (command == "watch" || command == "leave")
        {
            AlSeat s = AlSeatForUser(user.UserIdentifier);
            if (s != null) s.Leaving = true;
            else AlTell(user, "Already spectating / playing the main round.");
            return;
        }
        if (command.StartsWith("weapon "))
        {
            AlSeat s = AlSeatForUser(user.UserIdentifier);
            if (s == null || !AlAlive(s.Body)) return;
            string weapon = command.Substring(7).Trim();
            if (weapon != "fists" && weapon != "pipe" && weapon != "katana") { AlTell(user, "Use fists, pipe or katana."); return; }
            s.Body.RemoveWeaponItemType(WeaponItemType.Melee);
            if (weapon != "fists") s.Body.GiveWeaponItem(weapon == "pipe" ? WeaponItem.PIPE : WeaponItem.KATANA);
            return;
        }
        if (command == "" || command == "join") { AlJoin(user); return; }
        AlTell(user, "Unknown option. /guide");
    }
    catch (System.Exception ex) { AlFail(ex); }
}

private void AlBotTest(IUser host)
{
    if (alEnding || Game.IsGameOver) return;
    System.Collections.Generic.List<AlEntrant> alive = AlLivingMain();
    int independentSides = 0;
    System.Collections.Generic.HashSet<PlayerTeam> teams = new System.Collections.Generic.HashSet<PlayerTeam>();
    foreach (AlEntrant e in alive)
        if (e.User == null || e.User.UserIdentifier != host.UserIdentifier)
        {
            if (e.Team == PlayerTeam.Independent) independentSides++;
            else teams.Add(e.Team);
        }
    if (independentSides + teams.Count < 2) { AlTell(host, "Test needs at least TWO opposing living bots besides you. Use 1 human + 3 independent bots."); return; }
    AlUnfreeze();
    foreach (AlEntrant e in alive)
        if (e.User != null && e.User.IsBot)
        {
            alFrozen.Add(new AlFrozen { Player = e.Original, AI = e.Original.GetBotBehaviorActive(), Input = e.Original.IsInputEnabled });
            e.Original.SetBotBehaviorActive(false);
            e.Original.SetInputEnabled(false);
            e.Original.SetLinearVelocity(new Vector2(0f, 0f));
        }
    AlEntrant mine = AlMainForUser(host.UserIdentifier);
    if (mine == null) { AlUnfreeze(); return; }
    if (!mine.Dead && AlAlive(mine.Original)) mine.Original.Kill();
    mine.Dead = true;
    if (AlSeatForUser(host.UserIdentifier) == null) AlJoin(host);
    AlTell(host, "BOT TEST: main bots paused (gravity/hazards still apply). Fight trainer. /watch then /resume to finish normally.");
}

private void AlUnfreeze()
{
    foreach (AlFrozen f in alFrozen)
        if (AlAlive(f.Player)) { f.Player.SetBotBehaviorActive(f.AI); f.Player.SetInputEnabled(f.Input); }
    alFrozen.Clear();
}

private void AlSweepOwnedRooms()
{
    foreach (AlRoom room in alRooms)
        foreach (IObject obj in Game.GetObjectsByArea(room.Inside))
        {
            if (obj == null || obj.IsRemoved || obj is IPlayer) continue;
            bool owned = false;
            foreach (IObject keep in alObjects) if (keep.UniqueID == obj.UniqueID) { owned = true; break; }
            if (!owned) obj.Remove(); // Only inside the remote arena; never the main map.
        }
    for (int i = alBodies.Count - 1; i >= 0; --i)
        if (alBodies[i].IsRemoved) alBodies.RemoveAt(i);
}

private void AlDrawRooms()
{
    // Debug drawing is intentionally avoided: it may not render for online clients.
    foreach (AlRoom room in alRooms)
    {
        if (room.Label == null || room.Label.IsRemoved) continue;
        System.Collections.Generic.List<AlSeat> seats = AlRoomSeats(room);
        string text = "afterlife // " + (room.Index + 1);
        if (seats.Count > 0) text += "\n" + seats[0].Wins + " : " + (seats.Count > 1 ? seats[1].Wins.ToString() : "BOT");
        if (seats.Count > 0)
        {
            IPlayer other = seats.Count > 1 ? seats[1].Body : room.Tutor;
            text += "\nHP " + (AlAlive(seats[0].Body) ? seats[0].Body.GetHealth().ToString("0") : "0")
                + " : " + (AlAlive(other) ? other.GetHealth().ToString("0") : "0");
        }
        if (room.Result != "") text += "\n" + room.Result;
        if (room.Label.GetText() != text) room.Label.SetText(text);
    }
}

private void AlRemoveTutor(AlRoom room) { AlRemoveBody(room.Tutor); room.Tutor = null; }
private void AlRemoveBody(IPlayer p) { if (p != null && !p.IsRemoved) { p.SetUser(null, false); p.Remove(); } }
private bool AlAlive(IPlayer p) { return p != null && !p.IsRemoved && !p.IsDead; }
private bool AlIsOurBody(IPlayer p) { foreach (IPlayer ours in alBodies) if (ours.UniqueID == p.UniqueID) return true; return false; }
private AlEntrant AlMainForUser(int id) { foreach (AlEntrant e in alMain) if (e.User != null && e.User.UserIdentifier == id) return e; return null; }
private AlSeat AlSeatForUser(int id) { foreach (AlSeat s in alSeats) if (s.User.UserIdentifier == id) return s; return null; }
private System.Collections.Generic.List<AlSeat> AlRoomSeats(AlRoom r)
{
    System.Collections.Generic.List<AlSeat> result = new System.Collections.Generic.List<AlSeat>();
    foreach (AlSeat s in alSeats) if (s.Room == r && !s.Leaving && !s.User.IsRemoved) result.Add(s);
    return result;
}
private bool AlIsQuiet(IUser user)
{
    if (alQuiet.Contains(user.UserIdentifier)) return true;
    bool quiet;
    if (Game.SessionStorage != null && Game.SessionStorage.TryGetItemBool("quiet_" + user.UserIdentifier, out quiet) && quiet)
    { alQuiet.Add(user.UserIdentifier); return true; }
    return false;
}
private void AlTell(IUser user, string text, bool force = false)
{
    if (user != null && !user.IsRemoved && (force || !AlIsQuiet(user)))
        Game.ShowChatMessage(AL_PREFIX + text, new Color(235, 235, 235), user.UserIdentifier);
}
private void AlAnnounce(string text)
{
    foreach (IUser user in Game.GetActiveUsers()) if (!user.IsBot) AlTell(user, text);
}
private void AlGuide(IUser user, bool force)
{
    AlTell(user, "/afterlife - play after death. /watch - spectate. /quiet - hide tips.", force);
}
private void AlWelcomeAll()
{
    foreach (IUser user in Game.GetActiveUsers())
    {
        if (user.IsBot || user.IsRemoved || !alWelcomed.Add(user.UserIdentifier)) continue;
        bool welcomed;
        if (Game.SessionStorage != null && Game.SessionStorage.TryGetItemBool("welcomed_" + user.UserIdentifier, out welcomed) && welcomed) continue;
        AlGuide(user, false);
        if (Game.SessionStorage != null) Game.SessionStorage.SetItem("welcomed_" + user.UserIdentifier, true);
    }
}

private void AlRemoveFighters()
{
    foreach (AlSeat seat in alSeats)
        if (!seat.User.IsRemoved) seat.User.SetPlayer(seat.Main.Original != null && !seat.Main.Original.IsRemoved ? seat.Main.Original : null, false);
    foreach (IPlayer body in alBodies) AlRemoveBody(body);
    alBodies.Clear(); alSeats.Clear();
    foreach (AlRoom room in alRooms) { room.Tutor = null; room.HadPair = false; room.ResetAt = -1f; }
}

private void AlFail(System.Exception ex)
{
    alLastError = ex.GetType().Name + ": " + ex.Message;
    try { AlStop(); }
    catch (System.Exception cleanup) { alLastError += "; cleanup: " + cleanup.Message; }
    AlAnnounce("Disabled after error: " + alLastError);
}

private void AlStop()
{
    alStopped = true; alEnabled = false;
    try
    {
        AlUnfreeze();
        AlRemoveFighters();
    }
    finally
    {
        try
        {
            foreach (IObject obj in alObjects) if (obj != null && !obj.IsRemoved) obj.Remove();
            alObjects.Clear();
        }
        finally
        {
            if (alChangedWorld)
            {
                try
                {
                    AlRestoreMapCameras();
                    Game.SetCameraArea(alOldCamera);
                    Game.SetAllowedCameraModes(alOldModes);
                }
                finally
                {
                    // Avoid a second score increment after an already-scored finish.
                    Game.AutoScoreConditionEnabled = Game.IsGameOver && alScoreAwarded ? false : alOldAutoScore;
                    Game.AutoVictoryConditionEnabled = alOldAutoVictory;
                    alChangedWorld = false;
                }
            }
        }
    }
}

public void OnShutdown()
{
    AlStop();
    // The host disposes this script's registered callbacks on shutdown.
}
