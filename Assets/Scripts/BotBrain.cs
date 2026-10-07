using System.Collections.Generic;
using UnityEngine;

namespace TilesSkirmish
{
    /// <summary>
    /// Plays the bot seats. Runs on the master client only, once per bot per turn, at the moment the
    /// turn resolves - so a host that is replaced mid-match hands its bots over with the room rather
    /// than taking them along, and a bot never needs a network message of its own.
    ///
    /// **A bot sees what a player in its seat would see.** The host holds the whole board, and a bot
    /// reading it would walk straight to a hiding Rogue and aim at people behind a crag it has never
    /// looked past. So each bot keeps its own <see cref="FogOfWar"/>, recomputed from its own eye,
    /// bird and lit tile, and asks <see cref="MatchController.IsHiddenFrom"/> like the board does.
    /// What it has seen and lost sight of it remembers for a few turns, as a person would.
    ///
    /// It decides by scoring every order it could give - every tile it could walk to, every tile it
    /// could strike, every skill - and giving the best, with a little noise so two bots are not
    /// deadlocked over the same tile forever. Scores are in rough hit points: damage it expects to
    /// deal, minus damage it expects to take, minus what the mist would cost, plus a pull towards the
    /// fight that fades as it gets hurt. Every damage figure comes from the rules the resolver uses
    /// (<see cref="MatchController.DamageAfterCover"/>, <see cref="MatchController.BlastCells"/>,
    /// <see cref="MatchController.CellsForOrder"/>) so a bot can never want a shot the turn refuses.
    /// </summary>
    public class BotBrain
    {
        /// <summary>How long a bot keeps hunting an enemy it has lost sight of.</summary>
        const int MemoryTurns = 4;

        /// <summary>Chance an enemy is still on the tile it was seen on when the blow lands.</summary>
        const float HitChance = 0.7f;

        /// <summary>A target that cannot see the bot has no reason to step away from it.</summary>
        const float AmbushHitChance = 0.9f;

        /// <summary>A blast covers the tiles a target might step to, so it is harder to walk out of.</summary>
        const float BlastHitChance = 0.85f;

        /// <summary>What finishing someone is worth beyond the damage itself. Battle royales are won by kills.</summary>
        const float KillBonus = 12f;

        /// <summary>
        /// Chance an enemy who can see the bot aims at the tile it steps to rather than the one it
        /// was seen on. Not zero: a player who has watched a Knight close for three turns leads it.
        /// </summary>
        const float LeadChance = 0.3f;

        /// <summary>
        /// The same guess from the attacking side: how likely a foe that sees the bot's threat is
        /// to hold its ground anyway, and how much of the rest goes to the steps that close on the
        /// bot when the foe is out of its own reach. See <see cref="Whereabouts"/>.
        /// </summary>
        const float FlinchStay = 0.4f;
        const float ChaseShare = 0.7f;

        /// <summary>
        /// How likely a foe is to hold its ground when it cannot reach the bot from where it
        /// stands. Far less than <see cref="FlinchStay"/>: a blade out of its own reach has
        /// nothing to do on the tile it is on, and is coming. Priced at the flinch, an Archer
        /// shot at the tile a Knight was on every turn of its walk in, missed every one, and met
        /// it at full health - bot Knights took nearly nine duels in ten off bot Archers.
        /// </summary>
        const float ClosingStay = 0.15f;

        /// <summary>Upper bound on the noise added to each score, in hit points.</summary>
        const float Noise = 0.6f;

        /// <summary>
        /// How much more a blow is worth to a bot with no way to survive the turn - see
        /// <see cref="Cornered"/>. It has nothing left to protect, so the only thing still worth
        /// weighing is what it can take with it.
        /// </summary>
        const float CorneredStrike = 2f;

        /// <summary>
        /// How much less likely a hidden enemy is to be waiting in the mist than on safe ground.
        /// Not zero - a Rogue can spend a turn of it to stay unseen - but it is paying to stand there.
        /// </summary>
        const float MistHiding = 0.2f;

        /// <summary>
        /// What keeping a relic out of someone else's hands is worth, on top of what it gives the
        /// bot itself. Without it a bot at full health with its skills ready saw nothing in a
        /// relic at all, and let the fighter it was about to duel walk off with eight health.
        /// </summary>
        const float RelicDenial = 2f;

        /// <summary>
        /// Chance an enemy in sight who can step onto a ripening relic does, and that one already
        /// standing on it stays. Its tile and its turn are public, so this is the one step in the
        /// game a bot may expect of somebody for a reason other than being shot at.
        /// </summary>
        const float RelicLureStep = 0.55f;
        const float RelicLureStay = 0.75f;

        /// <summary>
        /// Chance, per enemy the bot cannot account for, that one of them is on the relic's tile
        /// as it ripens - what makes a blow thrown blind at that tile worth weighing - and the
        /// most it will believe however many are unaccounted for.
        /// </summary>
        const float RelicGuessEach = 0.18f;
        const float RelicGuessMost = 0.45f;

        /// <summary>How likely a guard that is ready goes up against a blow from the next tile. See <see cref="RiposteRisk"/>.</summary>
        const float GuardGuess = 0.3f;

        /// <summary>
        /// How likely a fighter with a blade, standing beside the bot and able to see it, swings
        /// at the tile the bot is on - which is what makes walking off that tile cost a parting
        /// blow. See <see cref="ThreatAt"/>.
        /// </summary>
        const float SwingChance = 0.7f;

        /// <summary>
        /// Of the times a foe leaves the tile a blade is swung at, how often it does so by a
        /// skill that gets it clear - a dash, a blink, a step into shadow - when it has one
        /// ready. The rest of the time it walks, and the parting blow finds it.
        /// </summary>
        const float CleanStepShare = 0.4f;

        class Sighting
        {
            public int Cell;
            public int Turn;

            /// <summary>
            /// It vanished in front of the bot: in sight on the last turn and hidden on this one,
            /// so the shroud closed over a tile the bot was watching. Cleared once it is out.
            /// </summary>
            public bool SawVanish;
        }

        class Memory
        {
            public FogOfWar Fog;
            public readonly Dictionary<int, Sighting> Seen = new Dictionary<int, Sighting>();

            /// <summary>
            /// Somewhere to go while nobody is in sight. Without it a bot that knew of no enemy
            /// drifted towards the centre by less than the noise, and the last two in a match could
            /// stand four tiles apart, unseen behind the woods, until the mist decided it for them.
            /// </summary>
            public int Wander = -1;
        }

        /// <summary>An enemy this bot knows about: in sight now, or remembered.</summary>
        struct Foe
        {
            public UnitState Unit;
            public ClassDef Def;
            public int Cell;
            public int Age;   // 0 when in sight this turn

            /// <summary>
            /// Unseen by the rules rather than out of sight, so it could be on any tile it can reach
            /// from <see cref="Cell"/> - see <see cref="HidingWeight"/>. Reach and Spread only mean
            /// anything while this is set: how far it could have got, and the total weight of the
            /// tiles it could be on, so each tile's share is one division.
            /// </summary>
            public bool Hidden;
            public int Reach;
            public float Spread;
        }

        readonly MatchController match;
        readonly Dictionary<int, Memory> memories = new Dictionary<int, Memory>();

        readonly List<Foe> foes = new List<Foe>();
        readonly List<int> candidates = new List<int>();
        readonly List<int> area = new List<int>();

        /// <summary>
        /// BlastSpill's own list, so scoring a position can never clobber a footprint
        /// <see cref="ConsiderSkill"/> is still reading.
        /// </summary>
        readonly List<int> spillArea = new List<int>();

        /// <summary>
        /// Tiles bots have already chosen to walk to this turn, and the Strength of the strongest
        /// one headed there. Two bots of equal Strength stepping onto one tile both stay put, and
        /// without this they would keep choosing it together. See <see cref="Refused"/>.
        /// </summary>
        readonly Dictionary<int, int> claimed = new Dictionary<int, int>();

        UnitState me;
        ClassDef def;
        Memory memory;
        float hpFrac;
        bool cornered;

        /// <summary>
        /// What blows the bot took last turn from nobody it can see - an archer past its sight, or
        /// someone shooting blind into the woods at where it was. Zero when a foe in sight explains
        /// the damage, since <see cref="ThreatAt"/> already counts that one.
        /// </summary>
        float unseenBlow;

        /// <summary>
        /// Enemies alive that the bot cannot see right now. The alive count is on everyone's top
        /// bar, so this is something a player in the seat knows too: how many people are out
        /// there that it has no line on.
        /// </summary>
        int unaccounted;

        /// <summary>
        /// Whether the order being scored leaves the bot's tile by a plain step, which is the
        /// one way of leaving that a blade beside it still answers. Dropped while a dash, a
        /// blink, a step into shadow or a charge is being weighed - see <see cref="ThreatAt"/>.
        /// </summary>
        bool plainStep = true;

        Order best;
        float bestScore;

        public BotBrain(MatchController match)
        {
            this.match = match;
        }

        /// <summary>Drops every bot's memory. A new match is a new map.</summary>
        public void Forget()
        {
            memories.Clear();
        }

        /// <summary>Called once before a turn's bots decide.</summary>
        public void BeginTurn()
        {
            claimed.Clear();
        }

        public Order Decide(int index)
        {
            me = match.Units[index];
            if (!me.Alive || match.Map == null) return new Order(OrderType.Wait, me.Cell);

            def = ClassLibrary.Get(me.Class);
            hpFrac = def.MaxHp <= 0 ? 1f : Mathf.Clamp01(me.Hp / (float)def.MaxHp);

            if (!memories.TryGetValue(me.ActorNumber, out memory))
            {
                memory = new Memory { Fog = new FogOfWar(match.Map.CellCount) };
                memories[me.ActorNumber] = memory;
            }

            Look();
            unseenBlow = UnseenBlow(index);
            PickWander();
            MapSafety();
            MapHeart();
            MapRelic();
            cornered = Cornered();

            best = new Order(OrderType.Wait, me.Cell);
            bestScore = float.MinValue;

            ConsiderWait();
            ConsiderMoves();
            ConsiderAttacks();
            for (int slot = 0; slot < ClassLibrary.MaxSkills; slot++) ConsiderSkill(slot);

            if (best.Type == OrderType.Move || (best.TargetCell != me.Cell && IsRelocation(best.Type)))
            {
                int strongest;
                claimed.TryGetValue(best.TargetCell, out strongest);
                claimed[best.TargetCell] = Mathf.Max(strongest, def.Strength);
            }

            return best;
        }

        bool IsRelocation(OrderType type)
        {
            SkillDef skill = def.SkillAt(ClassLibrary.SkillSlot(type));
            return skill != null && (skill.Kind == SkillKind.Dash || skill.Kind == SkillKind.Teleport
                                     || skill.Kind == SkillKind.Vanish);
        }

        // ------------------------------------------------------------ perception

        /// <summary>
        /// The same sight a player in this seat gets from MatchController.RenderNow: its own eye,
        /// its own bird, and the tile its bolt lit. Then updates what it remembers.
        /// </summary>
        void Look()
        {
            BattleMap map = match.Map;
            memory.Fog.Recompute(map, me.Cell, def.Vision);

            for (int i = 0; i < match.Birds.Count; i++)
                if (match.Birds[i].OwnerActor == me.ActorNumber)
                    memory.Fog.RevealAround(map, match.Birds[i].Cell, match.BirdVisionFor(me.ActorNumber));

            if (me.RevealTurns > 0) memory.Fog.RevealAround(map, me.RevealCell, 0);

            foes.Clear();
            unaccounted = 0;
            for (int i = 0; i < match.Units.Count; i++)
            {
                UnitState other = match.Units[i];
                if (MatchController.IsFriendly(me.ActorNumber, other.ActorNumber)) continue;

                if (!other.Alive)
                {
                    memory.Seen.Remove(other.ActorNumber);
                    continue;
                }

                bool hiddenNow = match.IsHiddenFrom(other, me.ActorNumber);
                bool inSight = !hiddenNow && memory.Fog.IsVisible(other.Cell);
                bool hidden = false;
                Sighting seen;

                if (!inSight) unaccounted++;

                if (inSight)
                {
                    if (!memory.Seen.TryGetValue(other.ActorNumber, out seen))
                        memory.Seen[other.ActorNumber] = seen = new Sighting();
                    seen.Cell = other.Cell;
                    seen.Turn = match.TurnNumber;
                    seen.SawVanish = false;
                }
                else if (memory.Seen.TryGetValue(other.ActorNumber, out seen))
                {
                    // Whether an enemy is hidden is only known to those who watched it vanish: the
                    // shroud over the tile it left, and the log line that goes with it, reach
                    // whoever could see that tile and nobody else. A bot that saw it last turn and
                    // does not now was watching when it went. One that lost sight of it first knows
                    // only that it is gone, like a person would.
                    if (hiddenNow && seen.Turn == match.TurnNumber - 1) seen.SawVanish = true;
                    if (!hiddenNow) seen.SawVanish = false;
                    hidden = seen.SawVanish;

                    // Looking at the spot and finding it empty is as good as forgetting - except for
                    // someone hidden, whose tile looks empty whether they are on it or not. Without
                    // that exception a bot looked straight at the tile a Rogue had just vanished
                    // from, saw nobody, and forgot it existed the turn it hid - the one moment a
                    // person watching would be surest it was close by.
                    bool stale = match.TurnNumber - seen.Turn > MemoryTurns;
                    if (stale || (!hidden && memory.Fog.IsVisible(seen.Cell)))
                    {
                        memory.Seen.Remove(other.ActorNumber);
                        continue;
                    }
                }
                else
                {
                    continue;
                }

                var foe = new Foe
                {
                    Unit = other,
                    Def = ClassLibrary.Get(other.Class),
                    Cell = seen.Cell,
                    Age = match.TurnNumber - seen.Turn,
                    Hidden = hidden,
                };

                if (hidden)
                {
                    foe.Reach = HidingReach(foe.Def, foe.Age);
                    match.Map.CellsInRange(foe.Cell, foe.Reach, area);
                    for (int c = 0; c < area.Count; c++) foe.Spread += HidingWeight(foe, area[c]);
                }

                foes.Add(foe);
            }
        }

        /// <summary>
        /// Blows landed on the bot last turn that no enemy in sight could have thrown. Blows land
        /// after moves, so they landed on the tile it is standing on now - which is where whoever
        /// threw them will aim again.
        /// </summary>
        float UnseenBlow(int index)
        {
            int[] blows = match.BlowsTaken;
            if (blows == null || index >= blows.Length || blows[index] <= 0) return 0f;

            for (int i = 0; i < foes.Count; i++)
                if (foes[i].Age == 0 && !foes[i].Hidden
                    && match.Map.Distance(foes[i].Cell, me.Cell) <= Reach(foes[i].Def, foes[i].Unit))
                    return 0f;

            return blows[index];
        }

        /// <summary>
        /// The furthest a unit can land a blow from where it stands: its attack, or a ready damaging
        /// skill. A Bolt reaches anywhere, so it says nothing about who is close and is left out.
        /// </summary>
        static int Reach(ClassDef def, UnitState unit)
        {
            int reach = def.AttackRange;
            for (int s = 0; s < ClassLibrary.MaxSkills; s++)
            {
                SkillDef skill = def.SkillAt(s);
                if (skill == null || !MatchController.SkillReady(unit, s)) continue;

                // A charge carries the attack as far as it runs, and lands it one tile further.
                if (skill.Kind == SkillKind.Charge)
                    reach = Mathf.Max(reach, skill.Range + def.AttackRange);
                else if (skill.Damage > 0 && skill.Kind != SkillKind.Bolt)
                    reach = Mathf.Max(reach, skill.Range + skill.Radius);
            }
            return reach;
        }

        /// <summary>
        /// How far a hidden enemy can be from where it was last seen: the step it vanished with,
        /// plus its longest stride for every other turn since. Only one of those turns can have
        /// been the vanish - the cooldown outlasts the memory.
        /// </summary>
        static int HidingReach(ClassDef foe, int age)
        {
            int step = 0, stride = foe.MoveRange;
            for (int s = 0; s < ClassLibrary.MaxSkills; s++)
            {
                SkillDef skill = foe.SkillAt(s);
                if (skill == null) continue;
                if (skill.Kind == SkillKind.Vanish) step = Mathf.Max(step, skill.Range);
                else if (skill.Kind == SkillKind.Dash || skill.Kind == SkillKind.Teleport)
                    stride = Mathf.Max(stride, skill.Range);
            }
            return step + Mathf.Max(0, age - 1) * stride;
        }

        /// <summary>
        /// How much a hidden enemy's whereabouts favour <paramref name="cell"/>: nothing where it
        /// cannot be, less in the mist it would be paying to stand in.
        ///
        /// The mist is what makes this worth having. In the final ring the tiles a Rogue can hide
        /// on without withering are a handful, less the ones the bot can see someone else standing
        /// on, so a blind swing there has real odds - and a person in the bot's seat would take it.
        /// </summary>
        float HidingWeight(Foe foe, int cell)
        {
            BattleMap map = match.Map;
            if (!map.IsPassable(cell) || map.Distance(foe.Cell, cell) > foe.Reach) return 0f;

            // Two units never share a tile, so one the bot can see standing there rules it out.
            int occupant = match.UnitAt(cell);
            if (occupant >= 0 && memory.Fog.IsVisible(cell)
                && !match.IsHiddenFrom(match.Units[occupant], me.ActorNumber))
                return 0f;

            return match.IsInZone(cell) ? 1f : MistHiding;
        }

        /// <summary>
        /// Keeps a passable tile well inside the ring to head for, and picks a new one once it is
        /// reached, seen, or overtaken by the mist. Only read while no enemy is known.
        /// </summary>
        void PickWander()
        {
            BattleMap map = match.Map;
            int target = memory.Wander;

            bool spent = target < 0 || target == me.Cell || map.Distance(me.Cell, target) <= 1
                         || !match.IsWithinZone(target, Mathf.Max(0, match.ZoneRadius - 2));
            if (!spent) return;

            int reach = Mathf.Max(0, match.ZoneRadius - 2);
            for (int attempt = 0; attempt < 20; attempt++)
            {
                int cell = Random.Range(0, map.CellCount);
                if (!map.IsPassable(cell) || !match.IsWithinZone(cell, reach)) continue;
                if (map.Distance(me.Cell, cell) <= 2) continue;

                memory.Wander = cell;
                return;
            }
            memory.Wander = match.ZoneCenter;
        }

        int[] stepsToSafety = new int[0];
        readonly Queue<int> frontier = new Queue<int>();

        /// <summary>
        /// Walking steps from every tile to ground the mist will not have at the end of this turn,
        /// or -1 where no path gets there. One breadth-first sweep outward from all the safe tiles
        /// at once, so every candidate is then a lookup. The same across bots, but cheap enough on a
        /// 14x14 board that sharing it is not worth a cache to invalidate.
        /// </summary>
        void MapSafety()
        {
            BattleMap map = match.Map;
            if (stepsToSafety.Length != map.CellCount) stepsToSafety = new int[map.CellCount];

            int radius = match.ZoneShrinksNextResolve ? match.ZoneRadius - 1 : match.ZoneRadius;
            frontier.Clear();

            for (int cell = 0; cell < map.CellCount; cell++)
            {
                bool safe = map.IsPassable(cell) && match.IsWithinZone(cell, radius);
                stepsToSafety[cell] = safe ? 0 : -1;
                if (safe) frontier.Enqueue(cell);
            }

            while (frontier.Count > 0)
            {
                int cell = frontier.Dequeue();
                int cx = map.X(cell), cy = map.Y(cell);

                for (int dy = -1; dy <= 1; dy++)
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        int nx = cx + dx, ny = cy + dy;
                        if ((dx == 0 && dy == 0) || !map.InBounds(nx, ny)) continue;

                        int next = map.Index(nx, ny);
                        if (stepsToSafety[next] >= 0 || !map.IsPassable(next)) continue;

                        stepsToSafety[next] = stepsToSafety[cell] + 1;
                        frontier.Enqueue(next);
                    }
            }
        }

        int[] stepsToHeart = new int[0];

        /// <summary>
        /// Walking steps from every tile to the centre of the ring, or -1 where no path gets
        /// there. The same sweep as <see cref="MapSafety"/>, from the one tile the mist never
        /// takes.
        ///
        /// It is what tells a bot that ground inside the ring is still a bad place to be. Safety
        /// was measured as the crow flies, so a spit of land in the Fens three tiles from the
        /// centre read as three tiles of margin - and an Archer walked to the end of one, was
        /// nine steps round the water from anywhere the mist would leave, and died there on full
        /// health with the only fighter it had to beat on twelve.
        /// </summary>
        void MapHeart()
        {
            BattleMap map = match.Map;
            if (stepsToHeart.Length != map.CellCount) stepsToHeart = new int[map.CellCount];
            for (int cell = 0; cell < stepsToHeart.Length; cell++) stepsToHeart[cell] = -1;

            int heart = match.ZoneCenter;
            if (!map.InBounds(heart)) return;

            frontier.Clear();
            stepsToHeart[heart] = 0;
            frontier.Enqueue(heart);

            while (frontier.Count > 0)
            {
                int cell = frontier.Dequeue();
                int cx = map.X(cell), cy = map.Y(cell);

                for (int dy = -1; dy <= 1; dy++)
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        int nx = cx + dx, ny = cy + dy;
                        if ((dx == 0 && dy == 0) || !map.InBounds(nx, ny)) continue;

                        int next = map.Index(nx, ny);
                        if (stepsToHeart[next] >= 0 || !map.IsPassable(next)) continue;

                        stepsToHeart[next] = stepsToHeart[cell] + 1;
                        frontier.Enqueue(next);
                    }
            }
        }

        /// <summary>
        /// Whether every way the bot has of ending this turn - holding, guarding, stepping, or a
        /// relocating skill - leaves it facing enough to kill it. Asked before anything is scored,
        /// because it changes what the scores are for: a bot that can still get clear should, and
        /// one that cannot should spend its last order on the blow that might win or draw the
        /// match rather than on a heal that will never land.
        ///
        /// Without this a hurt bot out of every good option held still - holding was the one order
        /// with anything left to offer, the heal - and was finished on the tile it chose.
        /// </summary>
        bool Cornered()
        {
            float least = Peril(me.Cell, false);

            for (int slot = 0; slot < ClassLibrary.MaxSkills; slot++)
            {
                SkillDef skill = def.SkillAt(slot);
                if (skill == null || !MatchController.SkillReady(me, slot)) continue;

                // The same half ResolveGuards takes off, and the same 0.5 the guard is scored at.
                if (skill.Kind == SkillKind.SelfGuard)
                    least = Mathf.Min(least, ThreatAt(me.Cell, false) * 0.5f + MistAt(me.Cell));
                else if (skill.Kind == SkillKind.Dash || skill.Kind == SkillKind.Teleport
                         || skill.Kind == SkillKind.Vanish)
                {
                    bool unseen = skill.Kind == SkillKind.Vanish || HiddenNextTurn();
                    match.CellsForOrder(me, ClassLibrary.OrderForSlot(slot), candidates);
                    for (int i = 0; i < candidates.Count; i++)
                        least = Mathf.Min(least, PerilOfStep(candidates[i], unseen));
                }
            }

            match.CellsForOrder(me, OrderType.Move, candidates);
            for (int i = 0; i < candidates.Count; i++)
                least = Mathf.Min(least, PerilOfStep(candidates[i], HiddenNextTurn()));

            return least >= me.Hp;
        }

        /// <summary>What ending the turn on <paramref name="cell"/> is expected to cost: the blows, the mist and any fire.</summary>
        float Peril(int cell, bool hidden)
        {
            return ThreatAt(cell, hidden) + MistAt(cell) + FireCost(cell, me.ActorNumber);
        }

        /// <summary>
        /// What burning ground on <paramref name="cell"/> costs whoever <paramref name="actor"/>
        /// is for ending this turn in it - nothing for its owner, nothing where the bot cannot see
        /// the tile. A fire it has not seen it learns of as a person would, by walking into it.
        /// </summary>
        float FireCost(int cell, int actor)
        {
            if (match.Fires.Count == 0 || !memory.Fog.IsVisible(cell)) return 0f;

            FireState fire = match.FireAt(cell);
            if (fire == null || MatchController.IsFriendly(fire.OwnerActor, actor)) return 0f;
            return fire.Damage;
        }

        int[] stepsToRelic = new int[0];

        /// <summary>
        /// Walking steps from every tile to the relic, or -1 where there is none or no path. The
        /// same sweep as <see cref="MapSafety"/>, from one tile instead of many. Its tile and its
        /// turn are announced to the whole room, so this is nothing the fog owes anyone.
        /// </summary>
        void MapRelic()
        {
            BattleMap map = match.Map;
            if (stepsToRelic.Length != map.CellCount) stepsToRelic = new int[map.CellCount];
            for (int cell = 0; cell < stepsToRelic.Length; cell++) stepsToRelic[cell] = -1;

            if (!match.Relic.Present) return;

            frontier.Clear();
            stepsToRelic[match.Relic.Cell] = 0;
            frontier.Enqueue(match.Relic.Cell);

            while (frontier.Count > 0)
            {
                int cell = frontier.Dequeue();
                int cx = map.X(cell), cy = map.Y(cell);

                for (int dy = -1; dy <= 1; dy++)
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        int nx = cx + dx, ny = cy + dy;
                        if ((dx == 0 && dy == 0) || !map.InBounds(nx, ny)) continue;

                        int next = map.Index(nx, ny);
                        if (stepsToRelic[next] >= 0 || !map.IsPassable(next)) continue;

                        stepsToRelic[next] = stepsToRelic[cell] + 1;
                        frontier.Enqueue(next);
                    }
            }
        }

        /// <summary>
        /// What lifting the relic would be worth to this bot, in hit points: the health it would
        /// actually gain, the turns of cooldown it would get back, and keeping both from whoever
        /// else was going to have them.
        /// </summary>
        float RelicWorth()
        {
            float gain = Mathf.Max(0, Mathf.Min(match.relicHeal, def.MaxHp + match.relicHeal - me.Hp));

            float skills = 0f;
            for (int slot = 0; slot < ClassLibrary.MaxSkills; slot++)
            {
                SkillDef skill = def.SkillAt(slot);
                if (skill != null) skills += me.Cooldowns[slot] * (skill.Damage > 0 ? 1f : 0.5f);
            }
            return gain + skills + RelicDenial;
        }

        /// <summary>
        /// What ending the turn on <paramref name="cell"/> does for the bot's chances at the relic.
        ///
        /// While it is still rising the only thing that matters is being able to arrive on time,
        /// so every tile from which the bot still can is worth the same - it does not have to walk
        /// straight at a tile the whole room is watching, only stay within reach of it. On the
        /// turn it ripens, and after, the tile itself is worth the relic less what standing on a
        /// publicly announced square is expected to cost.
        /// </summary>
        float RelicPull(int cell)
        {
            int left = match.RelicTurnsLeft;
            if (left < 0) return 0f;

            int steps = stepsToRelic[cell];
            if (steps < 0) return 0f;

            float worth = RelicWorth();

            if (left <= 1)
            {
                if (steps > 0) return worth * 0.3f / steps;

                // The heat: every enemy with no better target knows this tile and this turn.
                float heat = 1.5f + unaccounted * 1.2f;
                return worth - heat * (0.5f + (1f - hpFrac) * 1.2f);
            }

            // Orders left after this one, against steps still to walk.
            int late = steps - (left - 1);
            return late <= 0 ? worth * 0.45f : worth * 0.45f / (1 + late);
        }

        /// <summary>
        /// <see cref="Peril"/> for an order that walks to <paramref name="cell"/>, counting the chance
        /// it is turned back and the bot ends the turn where it started - see <see cref="Refused"/>.
        /// </summary>
        float PerilOfStep(int cell, bool hidden)
        {
            float refused = Refused(cell);
            float there = Peril(cell, hidden);
            return refused <= 0f ? there : refused * Peril(me.Cell, hidden) + (1f - refused) * there;
        }

        float MistAt(int cell)
        {
            int radius = match.ZoneShrinksNextResolve ? match.ZoneRadius - 1 : match.ZoneRadius;
            return Euclid(cell, match.ZoneCenter) > radius ? match.ZoneDamageThisTurn : 0f;
        }

        // ------------------------------------------------------------ candidates

        /// <summary>
        /// Where every order a bot weighs is written down while this is set, with its score -
        /// null in play, and set by <c>MatchSim.Trace</c> for the one turn somebody wants
        /// explained. A table says that bots lose a pairing; this says what the bot thought it
        /// was choosing between when it did the thing that lost it.
        /// </summary>
        public System.Text.StringBuilder Ledger;

        void Offer(OrderType type, int cell, float score)
        {
            score += Random.Range(0f, Noise);

            if (Ledger != null)
                Ledger.AppendLine("      " + me.Class + " " + type + " " + match.Map.X(cell) + "," + match.Map.Y(cell)
                                  + "  " + score.ToString("0.0"));

            if (score <= bestScore) return;

            bestScore = score;
            best = new Order(type, cell);
        }

        void ConsiderWait()
        {
            // Healing only happens if nothing lands, so it is worth little under fire - and nothing
            // to a bot that is cornered. That little could be the whole difference once a Volley was
            // ready: every tile one step away is still inside its square, so moving looked no safer
            // than standing, the heal tipped it, and a hurt bot held still to be shot.
            //
            // Never below nothing: a relic can carry a bot past its maximum, and "recover minus
            // three" would have made holding look like a wound.
            float heal = cornered ? 0f : Mathf.Max(0, Mathf.Min(match.waitHeal, def.MaxHp - me.Hp));
            float threat = ThreatAt(me.Cell, false);
            float score = Position(me.Cell, 1f, false) + heal * (threat > 0f ? 0.3f : 1.1f - hpFrac * 0.5f);
            Offer(OrderType.Wait, me.Cell, score);
        }

        void ConsiderMoves()
        {
            match.CellsForOrder(me, OrderType.Move, candidates);
            for (int i = 0; i < candidates.Count; i++)
                Offer(OrderType.Move, candidates[i], Landing(candidates[i], HiddenNextTurn()));
        }

        void ConsiderAttacks()
        {
            if (foes.Count == 0) return;

            float stay = Position(me.Cell, 1f, false) + AmbushBonus();
            float chance = me.Hidden ? AmbushHitChance : HitChance;

            // What the blow is actually worth out of hiding - the resolver's own rounding, so a
            // bot never expects a kill the ambush falls a point short of.
            int blow = me.Hidden ? def.AmbushDamage : def.AttackDamage;

            match.CellsForOrder(me, OrderType.Attack, candidates);
            for (int i = 0; i < candidates.Count; i++)
            {
                int target = candidates[i];
                float value = StrikeValue(target, blow, CoverRule.AlongTheLine, chance) - RiposteRisk(target);

                // Sword Cleave: the two flanking tiles take the same blow. Asked of the ring the
                // resolver walks, so a bot never counts a flank the swing will not reach.
                if (def.Passive == PassiveKind.Cleave)
                {
                    int direction = match.Map.RingDirection(me.Cell, target);
                    if (direction >= 0)
                        for (int side = -1; side <= 1; side += 2)
                        {
                            int flank = match.Map.RingStep(me.Cell, direction + side);
                            if (flank >= 0)
                                value += StrikeValue(flank, def.AttackDamage, CoverRule.AlongTheLine, chance);
                        }
                }

                // And what the blade still takes from a foe who walks out from under it.
                value += PartingValue(target, blow);

                if (value > 0f) Offer(OrderType.Attack, target, stay + value);
            }
        }

        /// <summary>
        /// What a blade swung at <paramref name="target"/> is worth for the times the foe the bot
        /// can see standing there walks away from it: the parting blow, at the chance it leaves
        /// and leaves on foot. The figure is the resolver's own
        /// (<see cref="MatchController.PartingDamage"/>), so a retune of the rule retunes the bot.
        ///
        /// Without it a blow at somebody likely to step was priced at the chance they stayed and
        /// nothing else, which is how it was before the rule existed.
        /// </summary>
        float PartingValue(int target, int blow)
        {
            if (!def.CatchesRetreat || match.Map.Distance(me.Cell, target) > 1) return 0f;

            for (int i = 0; i < foes.Count; i++)
            {
                Foe foe = foes[i];
                if (foe.Age != 0 || foe.Hidden || foe.Cell != target) continue;

                float gone = 1f - Whereabouts(foe, target);
                if (HasCleanStep(foe)) gone *= 1f - CleanStepShare;
                if (gone <= 0f) return 0f;

                int whole = match.DamageAfterCover(blow, me.Cell, target, CoverRule.AlongTheLine, false);
                int caught = match.PartingDamage(whole);
                if (caught <= 0) return 0f;

                float value = gone * Mathf.Min(caught, foe.Unit.Hp);
                if (caught >= foe.Unit.Hp) value += gone * KillBonus;
                return cornered ? value * CorneredStrike : value;
            }
            return 0f;
        }

        /// <summary>Whether a foe has a skill ready that takes it off its tile without walking.</summary>
        static bool HasCleanStep(Foe foe)
        {
            for (int slot = 0; slot < ClassLibrary.MaxSkills; slot++)
            {
                SkillDef skill = foe.Def.SkillAt(slot);
                if (skill == null || !MatchController.SkillReady(foe.Unit, slot)) continue;
                if (skill.Kind == SkillKind.Dash || skill.Kind == SkillKind.Teleport
                    || skill.Kind == SkillKind.Vanish || skill.Kind == SkillKind.Charge) return true;
            }
            return false;
        }

        void ConsiderSkill(int slot)
        {
            SkillDef skill = def.SkillAt(slot);
            if (skill == null || !MatchController.SkillReady(me, slot)) return;

            OrderType order = ClassLibrary.OrderForSlot(slot);

            // A skill spent now is not there next time, so it has to beat a plain order by a little.
            //
            // Except a damaging one, which is worth nothing held. The attack is there every turn;
            // a ready Volley unused is a turn of its damage thrown away. Charged the same toll as
            // Shield Wall, a Volley that shares the Archer's range was never worth more than the
            // arrow it replaced, and a lone target was shot at every time - so these lean the
            // other way, towards spending it and attacking on the turns it is cooling.
            float cost = skill.Damage > 0 ? -0.5f : 0.3f + skill.Cooldown * 0.25f;

            switch (skill.Kind)
            {
                case SkillKind.SelfGuard:
                {
                    float threat = ThreatAt(me.Cell, false);
                    if (threat <= 0f) return;
                    Offer(order, me.Cell, Position(me.Cell, 0.5f, false) - cost + RiposteHope(skill));
                    return;
                }

                case SkillKind.AreaBlast:
                {
                    if (foes.Count == 0) return;
                    float stay = Position(me.Cell, 1f, false) + AmbushBonus() - cost;

                    match.CellsForOrder(me, order, candidates);
                    for (int i = 0; i < candidates.Count; i++)
                    {
                        int centre = candidates[i];
                        if (!NearAFoe(centre, skill.Radius)) continue;

                        // Thrown across the ground, a crag on the way stops the whole blast.
                        if (skill.Cover != CoverRule.FromAbove && match.Map.CoverBetween(me.Cell, centre) >= 100)
                            continue;

                        match.BlastCells(skill, centre, area);
                        float value = 0f;
                        for (int c = 0; c < area.Count; c++)
                            value += StrikeValue(area[c], skill.Damage, skill.Cover, BlastHitChance);

                        // Ground left burning is worth a little past the blast itself: whoever it
                        // caught has to leave or pay again, and whoever it missed has fewer tiles
                        // to step to. Scaled off the blast's own value, so a fire on nobody is
                        // still worth nothing.
                        if (skill.Burns) value *= 1f + 0.08f * skill.Linger;

                        if (value > 0f) Offer(order, centre, stay + value);
                    }
                    return;
                }

                case SkillKind.Beam:
                {
                    if (foes.Count == 0) return;
                    float stay = Position(me.Cell, 1f, false) + AmbushBonus() - cost;

                    // Every tile in range is worth trying, not only tiles with somebody on them: a
                    // beam is aimed *through* people, so the best shot is often past the one you
                    // can see. The line it would actually cover comes from the resolver's own
                    // BeamCells, never from a walk of its own - a balance change to what stops a
                    // beam must not leave bots wanting shots the turn refuses.
                    match.CellsForOrder(me, order, candidates);
                    for (int i = 0; i < candidates.Count; i++)
                    {
                        match.BeamCells(skill, me.Cell, candidates[i], area);

                        float value = 0f;
                        for (int c = 0; c < area.Count; c++)
                            value += StrikeValue(area[c], skill.Damage, skill.Cover, BlastHitChance);

                        if (value > 0f) Offer(order, candidates[i], stay + value);
                    }
                    return;
                }

                case SkillKind.Bolt:
                {
                    if (foes.Count == 0) return;
                    float stay = Position(me.Cell, 1f, false) + AmbushBonus() - cost;

                    // Anywhere on the map, which is the point: it is the one blow that can reach a
                    // remembered position, at odds that fall the longer ago it was seen.
                    for (int i = 0; i < foes.Count; i++)
                    {
                        // And it is the answer to hiding - any blow drags a hidden unit out - so
                        // against one it is weighed on every tile the unit could be on, not only
                        // the one it vanished from.
                        if (foes[i].Hidden)
                        {
                            match.Map.CellsInRange(foes[i].Cell, foes[i].Reach, area);
                            for (int c = 0; c < area.Count; c++)
                            {
                                float guess = StrikeValue(area[c], skill.Damage, skill.Cover, 0.55f);
                                if (guess > 0f) Offer(order, area[c], stay + guess);
                            }
                            continue;
                        }

                        float chance = foes[i].Age == 0 ? 0.55f : 0.4f / foes[i].Age;
                        float value = StrikeValue(foes[i].Cell, skill.Damage, skill.Cover, chance);
                        if (value > 0f) Offer(order, foes[i].Cell, stay + value);
                    }
                    return;
                }

                case SkillKind.Dash:
                case SkillKind.Teleport:
                {
                    // Gets clear of a blade beside it, which a walk does not - see plainStep.
                    plainStep = false;
                    match.CellsForOrder(me, order, candidates);
                    for (int i = 0; i < candidates.Count; i++)
                        Offer(order, candidates[i], Landing(candidates[i], HiddenNextTurn()) - cost);
                    plainStep = true;
                    return;
                }

                case SkillKind.Vanish:
                {
                    // Hiding again while hidden only wastes the cooldown. It is no longer kept for
                    // escapes only: stepping unseen towards someone is how a Rogue gets its
                    // first blow in, and Position now credits that.
                    if (me.Hidden || foes.Count == 0) return;

                    plainStep = false;
                    match.CellsForOrder(me, order, candidates);
                    for (int i = 0; i < candidates.Count; i++)
                        Offer(order, candidates[i], Landing(candidates[i], true) - cost);
                    plainStep = true;
                    return;
                }

                case SkillKind.Charge:
                {
                    // Worth nothing with nobody to run at: it is the attack, brought somewhere.
                    if (foes.Count == 0) return;

                    plainStep = false;
                    match.CellsForOrder(me, order, candidates);
                    for (int i = 0; i < candidates.Count; i++)
                    {
                        float score = ChargeScore(candidates[i], skill);
                        if (score > float.MinValue) Offer(order, candidates[i], score);
                    }
                    plainStep = true;
                    return;
                }

                case SkillKind.Scout:
                {
                    // Worth sending while there is nobody to fight - it is how a bot finds someone.
                    bool hasBird = false;
                    for (int i = 0; i < match.Birds.Count; i++)
                        if (match.Birds[i].OwnerActor == me.ActorNumber) hasBird = true;

                    float stay = Position(me.Cell, 1f, false) - cost - (hasBird ? 1.5f : 0f);
                    int sight = match.BirdVisionFor(me.ActorNumber);

                    match.CellsForOrder(me, order, candidates);
                    for (int i = 0; i < candidates.Count; i++)
                    {
                        int cell = candidates[i];
                        if (!match.IsInZone(cell)) continue;   // the mist downs it at once

                        float unseen = UnseenFraction(cell, sight);
                        float value = unseen * (foes.Count == 0 ? 4f : 1.5f);
                        Offer(order, cell, stay + value);
                    }
                    return;
                }
            }
        }

        // ------------------------------------------------------------ scoring

        /// <summary>
        /// Expected damage to known enemies on <paramref name="cell"/>, weighted by the chance they
        /// are still there, plus a bonus for a blow that should finish them. Zero on a tile the bot
        /// has no reason to think anyone is standing on.
        /// </summary>
        float StrikeValue(int cell, int damage, CoverRule cover, float chance)
        {
            float value = 0f;
            for (int i = 0; i < foes.Count; i++)
            {
                float whereabouts = Whereabouts(foes[i], cell);
                if (whereabouts > 0f) value += FoeStrike(foes[i], cell, damage, cover, chance * whereabouts, me.Cell);
            }

            // And the one tile worth a blow at nobody: the relic's, on the turn it ripens.
            float guess = RelicGuess(cell);
            if (guess > 0f) value += guess * match.DamageAfterCover(damage, me.Cell, cell, cover, false);

            return cornered ? value * CorneredStrike : value;
        }

        /// <summary>
        /// What a blow from <paramref name="from"/> onto <paramref name="cell"/> is worth against
        /// one foe, at the <paramref name="odds"/> it is standing there when the blow lands: the
        /// damage, and a bonus for a blow that should finish it.
        /// </summary>
        float FoeStrike(Foe foe, int cell, int damage, CoverRule cover, float odds, int from)
        {
            int dealt = match.DamageAfterCover(damage, from, cell, cover, false);
            if (dealt <= 0) return 0f;

            float value = odds * Mathf.Min(dealt, foe.Unit.Hp);
            if (dealt >= foe.Unit.Hp) value += odds * KillBonus;
            return value;
        }

        readonly List<int> chargeSweep = new List<int>();
        readonly List<int> chargeSteps = new List<int>();

        /// <summary>
        /// What a charge aimed at <paramref name="target"/> is worth: where the run is likely to
        /// end, and what the blow at the end of it is likely to find.
        ///
        /// A charge is stopped by whoever is on its line once they have moved, so where it ends
        /// and what it hits both depend on the same step of the same foe. Each foe in sight is
        /// therefore tried on every tile it may end the turn on, and the run walked again for
        /// each - through <see cref="ChargeRun"/> and <see cref="ChargeSweep"/>, which follow the
        /// resolver's rules on the board as the bot can see it. A foe it only remembers, or one
        /// it watched vanish, is a guess at the tiles in front of where the run would rest.
        /// </summary>
        float ChargeScore(int target, SkillDef skill)
        {
            BattleMap map = match.Map;
            int heading = map.Heading(me.Cell, target);
            if (heading < 0) return float.MinValue;

            int strides = map.Strides(me.Cell, target);

            // Where the run ends if everyone the bot can see stays where they are.
            int rest = ChargeRun(heading, strides, -1, -1);

            float value = 0f;
            for (int k = 0; k < foes.Count; k++)
            {
                Foe foe = foes[k];

                if (foe.Age > 0 || foe.Hidden)
                {
                    ChargeSweep(rest, heading, chargeSweep);
                    for (int c = 0; c < chargeSweep.Count; c++)
                    {
                        float there = Whereabouts(foe, chargeSweep[c]);
                        if (there > 0f)
                            value += FoeStrike(foe, chargeSweep[c], def.AttackDamage, CoverRule.AlongTheLine,
                                HitChance * there, rest);
                    }
                    continue;
                }

                map.CellsInRange(foe.Cell, foe.Def.MoveRange, chargeSteps);
                chargeSteps.Add(foe.Cell);

                for (int s = 0; s < chargeSteps.Count; s++)
                {
                    int ends = chargeSteps[s];
                    float there = Whereabouts(foe, ends);
                    if (there <= 0f) continue;

                    int landed = ChargeRun(heading, strides, k, ends);
                    ChargeSweep(landed, heading, chargeSweep);
                    if (chargeSweep.Contains(ends))
                        value += FoeStrike(foe, ends, def.AttackDamage, CoverRule.AlongTheLine, HitChance * there, landed);
                }
            }

            if (cornered) value *= CorneredStrike;

            // Where it leaves the bot standing. Somebody on the line who stays is where the run
            // stops; if they go, it carries on to wherever the line next ends.
            float standing = Position(rest, 1f, false);
            int ahead = map.RingStep(rest, heading);
            int blocker = rest != target && ahead >= 0 ? SeenStandingOn(ahead, -1, -1) : -1;

            if (blocker >= 0)
            {
                float stays = Whereabouts(foes[blocker], foes[blocker].Cell);
                int beyond = ChargeRun(heading, strides, blocker, -1);
                if (stays < 1f && beyond != rest)
                    standing = stays * standing + (1f - stays) * Position(beyond, 1f, false);
            }

            // Spent like any damaging skill when there is a blow in it, and held like a dash
            // when it would only be a quicker way to walk.
            float cost = value > 0f ? -0.5f : 0.3f + skill.Cooldown * 0.25f;
            return standing + value - cost;
        }

        /// <summary>
        /// Where a charge down <paramref name="heading"/> ends, as the bot can foresee it: a step
        /// at a time until ground nobody can stand on or a fighter it can see in the way, the
        /// same two things that stop one in <c>MatchController.RunCharges</c>. Foe
        /// <paramref name="moved"/> is taken to be standing on <paramref name="movedTo"/> rather
        /// than where it is - or nowhere, for -1 - which is how each step it might take is tried.
        /// </summary>
        int ChargeRun(int heading, int strides, int moved, int movedTo)
        {
            BattleMap map = match.Map;
            int at = me.Cell;

            for (int step = 0; step < strides; step++)
            {
                int next = map.RingStep(at, heading);
                if (next < 0 || !map.IsPassable(next) || SeenStandingOn(next, moved, movedTo) >= 0) break;
                at = next;
            }
            return at;
        }

        /// <summary>
        /// The foe the bot can see standing on <paramref name="cell"/>, as an index into foes, or
        /// -1. Only one in sight: a fighter it has lost track of, or one that has vanished, stops
        /// a run exactly as well, and the bot finds that out by running into them.
        /// </summary>
        int SeenStandingOn(int cell, int moved, int movedTo)
        {
            for (int k = 0; k < foes.Count; k++)
            {
                if (foes[k].Age != 0 || foes[k].Hidden) continue;
                if ((k == moved ? movedTo : foes[k].Cell) == cell) return k;
            }
            return -1;
        }

        /// <summary>
        /// The tiles the blow at the end of a charge strikes from <paramref name="rest"/>: the
        /// one ahead and no other, cleave or no cleave - or none, where that tile is off the
        /// board or a crag, which is where the resolver strikes nothing. A list of one, so that
        /// a charge which one day strikes wider is an edit here and nowhere in the scoring.
        /// </summary>
        void ChargeSweep(int rest, int heading, List<int> into)
        {
            into.Clear();
            BattleMap map = match.Map;

            int ahead = map.RingStep(rest, heading);
            if (ahead >= 0 && map.CoverBetween(rest, ahead) < 100) into.Add(ahead);
        }

        /// <summary>
        /// The chance somebody the bot cannot see is standing on <paramref name="cell"/> when the
        /// blows land, for the one reason it may suppose so: the cell is the relic's and this is
        /// the turn it can be lifted. Nothing where the bot can see the tile and every tile beside
        /// it - nobody out of its sight can then reach it in a step.
        ///
        /// This is the blind shot a relic exists to invite, taken on the same knowledge a player
        /// has: where the relic is, when it ripens, and how many fighters are still unaccounted for.
        /// </summary>
        float RelicGuess(int cell)
        {
            if (unaccounted <= 0 || !match.Relic.Present || cell != match.Relic.Cell) return 0f;

            int left = match.RelicTurnsLeft;
            if (left > 1) return 0f;

            BattleMap map = match.Map;
            int cx = map.X(cell), cy = map.Y(cell);
            bool watched = true;

            for (int dy = -1; dy <= 1 && watched; dy++)
                for (int dx = -1; dx <= 1 && watched; dx++)
                {
                    int nx = cx + dx, ny = cy + dy;
                    if (map.InBounds(nx, ny) && !memory.Fog.IsVisible(map.Index(nx, ny))) watched = false;
                }

            return watched ? 0f : Mathf.Min(RelicGuessMost, RelicGuessEach * unaccounted);
        }

        /// <summary>
        /// What striking <paramref name="target"/> from the next tile risks having turned back on
        /// the bot: a foe it can see there, whose guard is ready and answers blows. Weighed at a
        /// guess, because the guard is given the same instant as the blow.
        /// </summary>
        float RiposteRisk(int target)
        {
            if (match.Map.Distance(me.Cell, target) > 1) return 0f;

            for (int i = 0; i < foes.Count; i++)
            {
                if (foes[i].Age != 0 || foes[i].Hidden || foes[i].Cell != target) continue;

                int riposte = foes[i].Def.RiposteDamage;
                if (riposte <= 0) return 0f;

                for (int slot = 0; slot < ClassLibrary.MaxSkills; slot++)
                {
                    SkillDef skill = foes[i].Def.SkillAt(slot);
                    if (skill != null && skill.Kind == SkillKind.SelfGuard
                        && MatchController.SkillReady(foes[i].Unit, slot))
                        return GuardGuess * riposte;
                }
            }
            return 0f;
        }

        /// <summary>
        /// What the bot's guard may turn back this turn: every enemy in sight on a neighbouring
        /// tile that fights at arm's length, at the chance it swings. Small beside the halving
        /// itself, and the reason a Knight with someone at its elbow braces a turn sooner.
        /// </summary>
        float RiposteHope(SkillDef guard)
        {
            if (guard.Riposte <= 0) return 0f;

            float hope = 0f;
            for (int i = 0; i < foes.Count; i++)
                if (foes[i].Age == 0 && !foes[i].Hidden && foes[i].Def.AttackRange <= 1
                    && match.Map.Distance(foes[i].Cell, me.Cell) <= 1)
                    hope += HitChance * 0.5f * guard.Riposte;
            return hope;
        }

        /// <summary>
        /// How likely <paramref name="foe"/> is to be standing on <paramref name="cell"/> once moves
        /// resolve - the other half of the dodge <see cref="ThreatAt"/> credits.
        ///
        /// With only that half, bots learned that a step aside beats standing in the line of fire
        /// and never learned that the other side knows it too. Everyone under threat stepped, every
        /// blow went to the tile its target had just left, and the last two in the final ring could
        /// trade misses for two hundred turns. A foe who can see it is in the bot's reach is now
        /// expected to move, and one still closing on the bot to step towards it, which is what
        /// a player leading a shot is reasoning.
        /// </summary>
        float Whereabouts(Foe foe, int cell)
        {
            // A relic ripening within its step is a reason to be on that tile that has nothing to
            // do with the bot, so it is weighed first and everything else shares what is left.
            float lure = RelicLure(foe);
            if (lure <= 0f) return Drift(foe, cell);

            float rest = (1f - lure) * Drift(foe, cell);
            return cell == match.Relic.Cell ? lure + rest : rest;
        }

        /// <summary>
        /// The chance <paramref name="foe"/> ends this turn on the relic's tile because it is the
        /// relic's tile: in sight, on it or a step from it, on the turn it can be lifted or after.
        /// </summary>
        float RelicLure(Foe foe)
        {
            if (foe.Hidden || foe.Age > 0 || !match.Relic.Present) return 0f;

            int left = match.RelicTurnsLeft;
            if (left > 1) return 0f;

            int relic = match.Relic.Cell;
            if (foe.Cell == relic) return RelicLureStay;
            if (match.Map.Distance(foe.Cell, relic) > foe.Def.MoveRange) return 0f;
            return CouldStepTo(foe, relic, false) ? RelicLureStep : 0f;
        }

        /// <summary>Where a foe is likely to be with no relic to draw it - see <see cref="Whereabouts"/>.</summary>
        float Drift(Foe foe, int cell)
        {
            BattleMap map = match.Map;

            // Hidden: an even guess across everywhere it could have slipped to since.
            if (foe.Hidden) return foe.Spread > 0f ? HidingWeight(foe, cell) / foe.Spread : 0f;

            // A memory is a guess at the one tile it was seen on, fading with age.
            if (foe.Age > 0) return cell == foe.Cell ? 0.4f / foe.Age : 0f;

            if (!Pressed(foe)) return cell == foe.Cell ? 1f : 0f;

            // A foe on safe ground does not dodge into the mist: that trades a blow that might land
            // for damage that certainly will. Counted as a way out, it made the last safe tile look
            // easy to walk out of, and a Knight on 2 HP holding it looked more likely gone than there.
            bool keepsSafe = MistAt(foe.Cell) <= 0f;
            bool staying = cell == foe.Cell;

            int step = map.Distance(foe.Cell, cell);
            if (!staying && (step > foe.Def.MoveRange || !CouldStepTo(foe, cell, keepsSafe))) return 0f;

            // Where it could go, and which of those close on the bot.
            bool closing = map.Distance(foe.Cell, me.Cell) > foe.Def.AttackRange;
            int nearest = int.MaxValue, nearestCount = 0, total = 0;

            match.Map.CellsInRange(foe.Cell, foe.Def.MoveRange, stepScratch);
            for (int i = 0; i < stepScratch.Count; i++)
            {
                int c = stepScratch[i];
                if (c == foe.Cell || !CouldStepTo(foe, c, keepsSafe)) continue;
                total++;

                int d = map.Distance(c, me.Cell);
                if (d < nearest) { nearest = d; nearestCount = 1; }
                else if (d == nearest) nearestCount++;
            }

            // Nowhere to go, so it holds whether it likes the odds or not.
            if (total == 0) return staying ? 1f : 0f;

            float holds = closing ? ClosingStay : FlinchStay;
            if (staying) return holds;

            float moving = 1f - holds;
            if (!closing || nearestCount == total) return moving / total;

            bool towards = map.Distance(cell, me.Cell) == nearest;
            return towards
                ? moving * ChaseShare / nearestCount
                : moving * (1f - ChaseShare) / (total - nearestCount);
        }

        readonly List<int> stepScratch = new List<int>();

        /// <summary>
        /// Whether the foe can see that the bot could hit it this turn, and so has a reason to
        /// step. Reach is the longest of the bot's attack and damaging skills.
        /// </summary>
        bool Pressed(Foe foe)
        {
            return SeesMe(foe) && match.Map.Distance(me.Cell, foe.Cell) <= Reach(def, me);
        }

        bool CouldStepTo(Foe foe, int cell, bool keepsSafe)
        {
            if (!match.Map.IsPassable(cell)) return false;
            if (keepsSafe && MistAt(cell) > 0f) return false;

            // Nor into somebody else's fire, for the reason it does not dodge into the mist: that
            // trades a blow that might land for one that will. This is the whole use of burning
            // ground - fewer tiles to step to is a fighter who can be read.
            if (keepsSafe && FireCost(cell, foe.Unit.ActorNumber) > 0f) return false;
            int occupant = match.UnitAt(cell);
            return occupant < 0 || match.Units[occupant] == foe.Unit;
        }

        /// <summary>
        /// Striking from hiding. This was a penalty - "fighting gives the hiding up" - and a Rogue
        /// that had just vanished, usually hurt, then spent every unseen turn doing nothing, which
        /// is the one thing hiding is not for. A blow nobody saw coming is the best one it has.
        /// </summary>
        float AmbushBonus()
        {
            return me.Hidden ? 1.5f : 0f;
        }

        /// <summary>
        /// Whether the bot will still be unseen when the enemy next acts. The counter ticks down at
        /// the end of the turn, so a bot on its last hidden turn is visible for the next one.
        /// </summary>
        bool HiddenNextTurn()
        {
            return me.InvisibleTurns > 1;
        }

        /// <summary>
        /// How good it is to end the turn standing on <paramref name="cell"/>: the mist, what the
        /// known enemies could do to it, cover, and how well it sets up the next blow.
        /// <paramref name="threatScale"/> is 0.5 behind a guard.
        /// </summary>
        float Position(int cell, float threatScale, bool hidden)
        {
            BattleMap map = match.Map;
            float score = 0f;

            // ---- the mist
            int radius = match.ZoneShrinksNextResolve ? match.ZoneRadius - 1 : match.ZoneRadius;
            float fromCentre = Euclid(cell, match.ZoneCenter);

            if (fromCentre > radius)
            {
                // Certain, and it keeps coming every turn spent out there - so it outweighs a blow
                // that only might land. Weighted as a guess, it left a Knight standing in the mist
                // for five turns sooner than step past a Rogue, and the mist killed it.
                //
                // Measured in steps rather than as the crow flies: a bot behind a lake is further
                // out than a straight line says, and the straight line walked it into the shore.
                int steps = stepsToSafety[cell] < 0 ? 12 : stepsToSafety[cell];
                score -= match.ZoneDamageThisTurn * 2.5f + steps * 3f;
                if (match.ZoneDamageThisTurn >= me.Hp) score -= 25f;
            }
            else
            {
                // The ring keeps closing, so keep a margin that matters more as the next shrink nears.
                float margin = radius - fromCentre;
                float wanted = match.TurnsUntilShrink < 0 ? 0f : match.TurnsUntilShrink <= 1 ? 2f : 1f;
                if (margin < wanted) score -= (wanted - margin) * 1.5f;

                // And on foot, not only as the crow flies: ground further from the centre by
                // its own paths than the ring is wide is ground the mist reaches before the
                // walk out of it is done. Nothing on open ground, where a walk is never longer
                // than the straight line. See MapHeart.
                int walk = stepsToHeart[cell] < 0 ? 12 : stepsToHeart[cell];
                if (walk > radius) score -= (walk - radius) * 1.5f;
            }

            // ---- burning ground: certain, like the mist, and it is gone in a turn or two
            float fire = FireCost(cell, me.ActorNumber);
            if (fire > 0f)
            {
                score -= fire * 1.6f;
                if (fire >= me.Hp) score -= 25f;
            }

            // ---- the relic, if one is rising or lying
            score += RelicPull(cell);

            // ---- danger: fear grows as health drops
            float threat = ThreatAt(cell, hidden) * threatScale;
            score -= threat * (0.5f + (1f - hpFrac) * 1.2f);
            if (threat >= me.Hp) score -= 10f;

            // ---- cover, only worth much when there is someone to take cover from
            score += map.CoverAt(cell) / 100f * (foes.Count > 0 ? 1.5f : 0.3f);

            // ---- the pull towards the fight, or towards the centre when there is none to find
            int target = Quarry(cell);
            if (target >= 0)
            {
                Foe foe = foes[target];
                int distance = map.Distance(cell, foe.Cell);

                // A ranged class keeps a melee one at arm's length plus one; everything else closes
                // to the reach of its own attack.
                int ideal = def.AttackRange;
                if (def.AttackRange > 1 && foe.Def.AttackRange <= 1) ideal = Mathf.Max(2, def.AttackRange - 1);

                // Hurt bots hang back - unless they are unseen. A Rogue usually vanishes because it
                // is hurt, and scaling its nerve by its health turned every hidden turn into a wait;
                // an enemy who cannot see it coming is exactly when to close.
                float eagerness = 0.3f + hpFrac * 1.1f;
                if (hidden) eagerness = Mathf.Max(0.9f, eagerness) * 1.5f;

                // Hanging back is for keeping health, and a cornered bot has none to keep. Left at
                // its hurt nerve, it stood out of its own reach and was shot from beyond it.
                if (cornered) eagerness = Mathf.Max(eagerness, 1.2f);

                int gap = distance - ideal;
                score -= Mathf.Abs(gap) * eagerness * (gap > 0 ? 1f : 0.6f);

                // The blow this tile sets up for next turn, weighed against the one ThreatAt says it
                // invites. Counting only the second made a healthy bot unwilling ever to step into
                // reach first, and two melee bots circled each other out of range until the mist
                // closed on them.
                if (distance <= def.AttackRange)
                {
                    int blow = hidden ? def.AmbushDamage : def.AttackDamage;
                    int dealt = match.DamageAfterCover(blow, cell, foe.Cell, CoverRule.AlongTheLine, false);
                    float nerve = hidden || cornered ? 1.2f : 0.4f + hpFrac * 0.6f;
                    score += dealt * 0.6f * nerve * (foe.Age == 0 ? 1f : 0.5f);
                }
            }
            else
            {
                int wander = memory.Wander >= 0 ? memory.Wander : match.ZoneCenter;
                score -= map.Distance(cell, wander) * 0.8f;
            }

            return score;
        }

        /// <summary>
        /// What an order that walks to <paramref name="cell"/> is worth: <see cref="Position"/> there
        /// if the step lands, and where the bot already stands if it is turned back.
        ///
        /// This used to be Position alone, less a flat 3 for a tile someone was standing on - which
        /// priced a step that could never land as a step that had landed. In the last ring a Knight
        /// on 2 HP held the only safe tile; the Knight and Rogue beside it, both near full health,
        /// walked at that tile for three turns, balked each time, and died in the mist. Scored as
        /// what it is, a refused step is a turn spent standing in the mist, and the blow that clears
        /// the tile wins easily.
        /// </summary>
        float Landing(int cell, bool hidden)
        {
            float refused = Refused(cell);
            float there = Position(cell, 1f, hidden);
            return refused <= 0f ? there : refused * Position(me.Cell, 1f, hidden) + (1f - refused) * there;
        }

        /// <summary>
        /// The chance a step to <paramref name="cell"/> is turned back, by the two refusals
        /// ResolveMovement has: an occupant who stays, or a contest the bot cannot win.
        ///
        /// Only an occupant the bot can see counts. A Rogue hidden on the tile turns the step back
        /// just the same, and the bot learns of it only as a person would, by walking into it.
        /// </summary>
        float Refused(int cell)
        {
            if (cell == me.Cell) return 0f;

            // Another bot is already headed there. As strong or stronger, and this one is shouldered
            // off or deadlocks - which also spoils the move of the bot that got there first.
            int strongest;
            if (claimed.TryGetValue(cell, out strongest) && strongest >= def.Strength) return 1f;

            int occupant = match.UnitAt(cell);
            if (occupant < 0) return 0f;

            for (int i = 0; i < foes.Count; i++)
                if (foes[i].Unit == match.Units[occupant] && foes[i].Age == 0 && !foes[i].Hidden)
                    return Whereabouts(foes[i], cell);
            return 0f;
        }

        /// <summary>
        /// The damage known enemies could plausibly land on <paramref name="cell"/> next turn: the
        /// best of each one's attack and damaging skills from where it stands, a fraction of that
        /// for one who would have to close first, and less again for one who could not see the tile.
        /// </summary>
        float ThreatAt(int cell, bool hidden)
        {
            BattleMap map = match.Map;
            float total = 0f;

            for (int i = 0; i < foes.Count; i++)
            {
                Foe foe = foes[i];
                int distance = map.Distance(foe.Cell, cell);
                float worst = 0f;

                if (distance <= foe.Def.AttackRange)
                    worst = match.DamageAfterCover(foe.Def.AttackDamage, foe.Cell, cell, CoverRule.AlongTheLine, false);
                else if (distance <= foe.Def.AttackRange + foe.Def.MoveRange + 1)
                    worst = foe.Def.AttackDamage * 0.35f;

                for (int s = 0; s < ClassLibrary.MaxSkills; s++)
                {
                    SkillDef skill = foe.Def.SkillAt(s);
                    if (skill == null || !MatchController.SkillReady(foe.Unit, s)) continue;

                    // A charge brings the foe's own attack as far as it runs and one tile on, down
                    // one of the eight lines out of it and onto nothing beside that line - so a
                    // tile off those lines is out of it, which is the whole of how to stand
                    // against one. It strikes from the next tile when it gets there, so only the
                    // cover of the tile itself counts, which is what "from above" measures.
                    if (skill.Kind == SkillKind.Charge && map.Heading(foe.Cell, cell) >= 0
                        && map.Strides(foe.Cell, cell) <= skill.Range + 1)
                        worst = Mathf.Max(worst, 0.8f * match.DamageAfterCover(
                            foe.Def.AttackDamage, cell, cell, CoverRule.FromAbove, false));

                    if (skill.Damage <= 0) continue;

                    if (skill.Kind == SkillKind.AreaBlast && distance <= skill.Range + skill.Radius)
                        worst = Mathf.Max(worst, match.DamageAfterCover(skill.Damage, foe.Cell, cell, skill.Cover, false));
                    // A beam reaches its range in a line, so a tile inside that range is as
                    // dangerous as one a blast could centre on - and more so, since standing behind
                    // somebody else is no shelter from it.
                    else if (skill.Kind == SkillKind.Beam && distance <= skill.Range)
                        worst = Mathf.Max(worst, match.DamageAfterCover(skill.Damage, foe.Cell, cell, skill.Cover, false));
                    else if (skill.Kind == SkillKind.Bolt)
                        worst = Mathf.Max(worst, skill.Damage * 0.25f);
                }

                float weight = foe.Age == 0 ? 1f : 0.5f;

                // Blows are aimed at tiles, and moves resolve before them - so an enemy who can see
                // the bot aims at the tile it is standing on, and any other tile is only hit by a
                // guess or by the edge of a blast aimed at this one. Scoring every tile in reach
                // alike made stepping aside look no safer than standing still: a hurt Knight at the
                // edge of a Mage's range saw a step closer as walking into the fire, stood where it
                // was, and was shot on every turn it waited.
                if (cell != me.Cell && SeesMe(foe))
                {
                    worst = Mathf.Max(worst * LeadChance, BlastSpill(foe, cell));

                    // Unless it is a blade, standing beside the bot. That one follows a plain
                    // step off this tile - the parting blow - so walking away from it is cheaper
                    // than standing under it and no longer free. A skill that gets clear is.
                    if (plainStep && foe.Age == 0 && !foe.Hidden && foe.Def.CatchesRetreat
                        && map.Distance(foe.Cell, me.Cell) <= 1)
                    {
                        int whole = match.DamageAfterCover(foe.Def.AttackDamage, foe.Cell, me.Cell,
                            CoverRule.AlongTheLine, false);
                        worst = Mathf.Max(worst, match.PartingDamage(whole) * SwingChance);
                    }
                }

                // People aim at what they can see. A hidden bot, or a tile out of that enemy's sight,
                // is far less likely to be where the blow goes.
                bool seen = distance <= foe.Def.Vision && map.HasLineOfSight(foe.Cell, cell);
                if (hidden) weight *= 0.25f;
                else if (!seen) weight *= 0.5f;

                total += worst * weight;
            }

            // Someone the bot cannot see is shooting at this tile. Whoever it is aimed here last
            // turn and will likely aim here again, so stepping off it is the one sure answer - as
            // with a foe in sight, only a shooter who leads the bot catches it on the next tile.
            if (unseenBlow > 0f)
            {
                float blow = cell == me.Cell ? unseenBlow : unseenBlow * LeadChance;
                total += hidden ? blow * 0.25f : blow;
            }
            return total;
        }

        /// <summary>Whether this enemy can see the bot where it stands now, and so knows where to aim.</summary>
        bool SeesMe(Foe foe)
        {
            if (me.Hidden) return false;
            return match.Map.Distance(foe.Cell, me.Cell) <= foe.Def.Vision
                   && match.Map.HasLineOfSight(foe.Cell, me.Cell);
        }

        /// <summary>
        /// What a ready blast from this enemy, aimed at the bot's current tile, would still do on
        /// <paramref name="cell"/>. A step out of a Fireball's centre can still be a step into its
        /// cross, and only the resolver's own footprint can say which.
        /// </summary>
        float BlastSpill(Foe foe, int cell)
        {
            float spill = 0f;
            for (int s = 0; s < ClassLibrary.MaxSkills; s++)
            {
                SkillDef skill = foe.Def.SkillAt(s);
                if (skill == null || skill.Kind != SkillKind.AreaBlast || skill.Damage <= 0
                    || !MatchController.SkillReady(foe.Unit, s)) continue;
                if (match.Map.Distance(foe.Cell, me.Cell) > skill.Range) continue;

                match.BlastCells(skill, me.Cell, spillArea);
                if (spillArea.Contains(cell))
                    spill = Mathf.Max(spill, match.DamageAfterCover(skill.Damage, foe.Cell, cell, skill.Cover, false));
            }
            return spill;
        }

        /// <summary>
        /// Which enemy to go after from <paramref name="cell"/>: the one that is cheapest to finish,
        /// counting distance against it. Returns an index into foes, or -1.
        /// </summary>
        int Quarry(int cell)
        {
            int chosen = -1;
            float cheapest = float.MaxValue;

            for (int i = 0; i < foes.Count; i++)
            {
                float cost = foes[i].Unit.Hp + match.Map.Distance(me.Cell, foes[i].Cell) * 3f + foes[i].Age * 2f;
                if (cost >= cheapest) continue;
                cheapest = cost;
                chosen = i;
            }
            return chosen;
        }

        bool NearAFoe(int cell, int radius)
        {
            for (int i = 0; i < foes.Count; i++)
                if (match.Map.Distance(cell, foes[i].Cell) <= radius + (foes[i].Hidden ? foes[i].Reach : 0))
                    return true;
            return false;
        }

        float UnseenFraction(int centre, int radius)
        {
            BattleMap map = match.Map;
            int total = 0, unseen = 0;
            int ox = map.X(centre), oy = map.Y(centre);

            for (int y = oy - radius; y <= oy + radius; y++)
                for (int x = ox - radius; x <= ox + radius; x++)
                {
                    if (!map.InBounds(x, y)) continue;
                    int cell = map.Index(x, y);
                    if (map.Distance(centre, cell) > radius) continue;

                    total++;
                    if (!memory.Fog.IsVisible(cell)) unseen++;
                }

            return total == 0 ? 0f : unseen / (float)total;
        }

        /// <summary>The mist is a circle (see MatchController.IsWithinZone), so it is measured as one.</summary>
        float Euclid(int a, int b)
        {
            BattleMap map = match.Map;
            int dx = map.X(a) - map.X(b), dy = map.Y(a) - map.Y(b);
            return Mathf.Sqrt(dx * dx + dy * dy);
        }
    }
}
