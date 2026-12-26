// Real game-tick functional scenarios, compiled only into the isolated test mod.
using System;
using System.Collections.Generic;
using System.Linq;
using Axolotl;
using HarmonyLib;
using MoeLotlExpansion;
using RigorMortis;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;
using Verse.AI;

namespace MoeLotlExpansionTests
{
    [HarmonyPatch(typeof(AxolotlPawnMoveFlyer), nameof(AxolotlPawnMoveFlyer.FallOnGroundDo))]
    internal static class LandingProbe
    {
        internal static AxolotlCaughtOne Target;
        internal static Pawn Landed;
        internal static bool? Notified;
        internal static bool Impact;
        private static void Postfix(AxolotlPawnMoveFlyer __instance, bool __runOriginal)
        {
            if (__instance != Target) return;
            // Check respawn here, before the subsequent randomized impact can kill the pawn.
            if (__instance.GetPawn?.Spawned == true) Landed = __instance.GetPawn;
            Notified = __runOriginal;
        }
    }

    [HarmonyPatch(typeof(AxolotlCaughtOne), nameof(AxolotlCaughtOne.AffectPawn))]
    internal static class ImpactProbe
    {
        private static void Postfix(AxolotlCaughtOne __instance)
        {
            if (__instance == LandingProbe.Target) LandingProbe.Impact = true;
        }
    }

    public sealed class FunctionalGame : GameComponent
    {
        private IEnumerator<int> steps;
        private int resumeAt;
        private bool finished;
        private Pawn actor, other, zombie;
        private Map map;
        public static Pawn ObservedAttacker, ObservedTarget;
        public static int Costs, DispelCalls, ProjectileHits, MeleeHits;
        public static float ActualDispel;
        public FunctionalGame(Game game) { }
        private static ThingDef Def(string name) => DefDatabase<ThingDef>.GetNamed(name);
        private static Thing Make(string name, int count = 1)
        { var thing = ThingMaker.MakeThing(Def(name)); thing.stackCount = count; return thing; }
        private static Thing Pill(string name, int count = 1) => Make("MX_" + name + "Pill", count);
        private static void Check(bool ok, string label) => SmokeLog.Check(ok, "functional: " + label);
        private static void Clear(Pawn pawn, string name)
        { foreach (var h in pawn.health.hediffSet.hediffs.Where(h => h.def.defName == name).ToList()) pawn.health.RemoveHediff(h); }
        private static void Stop(Pawn pawn) { pawn.jobs.StopAll(); pawn.mindState.enemyTarget = null; pawn.mindState.lastCombatantTick = -99999; }
        private static MedicinePendant Wear(Pawn pawn)
        { var p = (MedicinePendant)Make("MX_MedicinePendant"); pawn.apparel.Wear(p); return p; }
        private static PawnMedicinePolicy Policy(Pawn pawn) => PendantManager.Instance.For(pawn);
        private IntVec3 Cell(int x, int z) => new IntVec3(map.Center.x + x, 0, map.Center.z + z);
        private Pawn Living(int x)
        {
            var pawn = PawnGenerator.GeneratePawn(DefDatabase<PawnKindDef>.GetNamed("AxolotlCombatant_Physics"), Faction.OfPlayer);
            GenSpawn.Spawn(pawn, Cell(x, 0), map);
            var qi = pawn.TryGetComp<CompAxolotlEnergy>();
            if (qi.PawnHediff == null) pawn.health.AddHediff(AxolotlHediffDefOf.Axolotl_LotlQi);
            qi.PawnHediff.Severity = 3; qi.Energy = qi.EnergyMax;
            pawn.skills.GetSkill(SkillDefOf.Melee).Level = 20; pawn.skills.GetSkill(SkillDefOf.Shooting).Level = 20;
            return pawn;
        }
        private void Move(Pawn pawn, IntVec3 cell) { Stop(pawn); pawn.Position = cell; }
        private static void Hold(Pawn pawn)
        { var job = JobMaker.MakeJob(JobDefOf.Wait); job.expiryInterval = 20000; pawn.jobs.TryTakeOrderedJob(job, JobTag.Misc); }
        private void Equip(string name)
        {
            foreach (var weapon in actor.equipment.AllEquipmentListForReading.ToList()) { actor.equipment.Remove(weapon); weapon.Destroy(); }
            var def = Def(name);
            actor.equipment.AddEquipment((ThingWithComps)ThingMaker.MakeThing(def, def.MadeFromStuff ? GenStuff.DefaultStuffFor(def) : null));
        }
        private static void Observe(Pawn attacker, Pawn target)
        { ObservedAttacker = attacker; ObservedTarget = target; Costs = DispelCalls = ProjectileHits = MeleeHits = 0; ActualDispel = 0; }
        public override void GameComponentUpdate()
        {
            if (!GenCommandLine.CommandLineArgPassed("mx-functional") || finished || Current.ProgramState != ProgramState.Playing || Find.CurrentMap == null || LongEventHandler.AnyEventNowOrWaiting) return;
            if (Find.TickManager.TicksGame < resumeAt) return;
            try
            {
                if (steps == null) { SmokeLog.Write("FUNCTIONAL_BEGIN"); steps = Run().GetEnumerator(); }
                if (!steps.MoveNext()) { finished = true; SmokeLog.Write("FUNCTIONAL_COMPLETE checks=" + SmokeLog.Checks); Application.Quit(); }
                else { resumeAt = Find.TickManager.TicksGame + steps.Current; Find.TickManager.CurTimeSpeed = TimeSpeed.Superfast; }
            }
            catch (Exception e) { finished = true; SmokeLog.Write("FUNCTIONAL_FAIL " + e); Application.Quit(); }
        }
        private IEnumerable<int> Run()
        {
            map = Find.CurrentMap;
            // Clear only the generated test arena. Keep native defs and combat calculations intact.
            for (int x = -18; x <= 18; x++) for (int z = -12; z <= 12; z++)
            {
                IntVec3 c = Cell(x, z);
                foreach (var thing in c.GetThingList(map).ToList()) if (!(thing is Pawn)) thing.Destroy();
                map.terrainGrid.SetTerrain(c, DefDatabase<TerrainDef>.GetNamed("Soil"));
                map.roofGrid.SetRoof(c, null);
            }
            actor = Living(-8); other = Living(-5);
            zombie = RMUtility.TryCreateZombie(DefDatabase<MutantDef>.GetNamed("RM_GreenZombie"), faction: Faction.OfPlayer);
            AccessTools.Field(typeof(CompYinAndMalevolent), "dontHateSunlight").SetValue(zombie.TryGetComp<CompYinAndMalevolent>(), true);
            GenSpawn.Spawn(zombie, Cell(8, 0), map);
            foreach (bool cultivated in new[] { false, true })
            {
                var kind = cultivated ? DefDatabase<PawnKindDef>.GetNamed("AxolotlCombatant_Physics") : PawnKindDefOf.Colonist;
                var victim = PawnGenerator.GeneratePawn(kind, Faction.OfPlayer);
                Check((victim.TryGetComp<Comp_Cultivation>() != null) == cultivated, "victim cultivation=" + cultivated);
                GenSpawn.Spawn(victim, Cell(7, 5), map);
                var dest = Cell(-2, 5);
                var caught = (AxolotlCaughtOne)PawnFlyer.MakeFlyer(Def("Axolotl_CaughtOne"), victim, dest, null, null);
                caught.zombie = zombie;
                caught.cell = dest;
                LandingProbe.Target = caught;
                LandingProbe.Landed = null;
                LandingProbe.Notified = null;
                LandingProbe.Impact = false;
                GenSpawn.Spawn(caught, dest, map);
                for (int i = 0; i < 90 && !caught.Destroyed; i++) yield return 1;
                SmokeLog.Write($"LANDING destroyed={caught.Destroyed} spawned={victim.Spawned} dead={victim.Dead} notified={LandingProbe.Notified} impact={LandingProbe.Impact}");
                Check(caught.Destroyed && LandingProbe.Landed == victim && (victim.Spawned || victim.Dead), "caught victim landed");
                Check(LandingProbe.Notified == cultivated, "original skill callback=" + cultivated);
                Check(LandingProbe.Impact, "caught impact completed");
                LandingProbe.Target = null;
                LandingProbe.Landed = null;
                if (victim.Spawned) victim.DeSpawn();
            }
            var pendant = Wear(actor); var zp = Wear(zombie);
            var qi = actor.TryGetComp<CompAxolotlEnergy>();
            var policy = Policy(actor);
            pendant.Load(Pill("Recovery", 3), 3); qi.Energy = 0;
            yield return 240;
            Check(pendant.Count(Def("MX_RecoveryPill")) == 3 && policy.pendingMedicine == null, "default-off does not consume low-qi medicine");
            policy.autoUse = true; policy.For(Def("MX_RecoveryPill")).mode = AutoMedicineMode.Conditional;
            qi.Energy = 0;
            for (int i = 0; i < 65 && policy.pendingMedicine == null; i++) yield return 1;
            Check(policy.pendingMedicine != null, "auto recovery creates delayed delivery");
            policy.autoUse = false;
            yield return 120;
            Check(pendant.Count(Def("MX_RecoveryPill")) == 3 && policy.pendingMedicine == null, "switch off cancels without consumption");
            Check(PendantManager.Instance.Start(pendant, pendant.Contents.First(), true).Accepted, "manual works while auto off");
            actor.apparel.Remove(pendant);
            yield return 120;
            Check(pendant.Total == 3 && policy.pendingMedicine == null, "unequip cancels delivery with stock intact");
            other.apparel.Wear(pendant);
            Check(!Policy(other).autoUse && !Policy(other).autoRefill && Policy(other).entries.All(e => e.target == 0), "new owner inherits no permissions or procurement");
            other.apparel.Remove(pendant); actor.apparel.Wear(pendant);
            policy.autoUse = true; qi.Energy = 0;
            for (int i = 0; i < 65 && policy.pendingMedicine == null; i++) yield return 1;
            Check(PendantManager.Instance.Start(pendant, pendant.Contents.First(), true).Accepted, "manual replaces pending automatic request");
            yield return 130;
            Check(pendant.Count(Def("MX_RecoveryPill")) == 2, "competing manual and auto consume one");
            Check(!PendantManager.Instance.Start(pendant, pendant.Contents.First(), true).Accepted,
                "manual pendant cannot bypass recovery cooldown");
            qi.Energy = 0;
            yield return 450;
            Check(pendant.Count(Def("MX_RecoveryPill")) == 2 && policy.pendingMedicine == null,
                "automatic recovery waits beyond ordinary delivery gap");
            policy.autoUse = false;
            for (int i = 0; i < 210 && PendantManager.EffectRemaining(actor, Def("MX_RecoveryPill")) > 0; i++) yield return 10;
            qi.Energy = 0;
            Check(MedicineService.CanUse(pendant.Contents.First(), actor).Accepted, "recovery available after an hour");

            // One actual full-speed industrial-stove batch with four connected pillars.
            var stove = (Building_AlchemyStove_Industrial)ThingMaker.MakeThing(Def("Axolotl_AlchemyStove_Industrial"));
            GenSpawn.Spawn(stove, Cell(0, 10), map);
            foreach (IntVec3 cell in new[] { Cell(-2, 10), Cell(2, 10), Cell(0, 8), Cell(0, 12) })
            {
                var pillar = (Building_DeputyStove_Industrial)ThingMaker.MakeThing(Def("Axolotl_DeputyStove_Industrial"));
                GenSpawn.Spawn(pillar, cell, map);
                Check(stove.Action_TryConnect(pillar), "industrial pillar connects");
            }
            stove.Action_ResetTargetPill(Def("MX_RecoveryPill"));
            var preparation = Make("MX_RecoveryPreparation", 5);
            stove.Action_AddRefineStuff(preparation);
            stove.Comp_Refuelable.Refuel(62f);
            stove.Action_UpdateAlstState();
            Check(stove.IsStart && stove.CurrentTargetPill_StuffCount == 5 && stove.CurrentTargetPill_ProgressMax == 4f && stove.Comp_Refuelable.Fuel == 62f,
                "four-pillar stove starts a five-preparation recovery batch with exact fuel");
            int recoveryBefore = map.listerThings.ThingsOfDef(Def("MX_RecoveryPill")).Sum(t => t.stackCount);
            int batchStart = Find.TickManager.TicksGame;
            var stoveTick = AccessTools.Method(typeof(Building_AlchemyStove_Industrial), "UpdateAlstProgressAndConsumeConnectDestFuel");
            int progressIntervals = 0;
            for (; progressIntervals < 723 && map.listerThings.ThingsOfDef(Def("MX_RecoveryPill")).Sum(t => t.stackCount) == recoveryBefore; progressIntervals++)
                stoveTick.Invoke(stove, new object[] { 60 });
            int recoveryAfter = map.listerThings.ThingsOfDef(Def("MX_RecoveryPill")).Sum(t => t.stackCount);
            int progressTicks = progressIntervals * 60;
            SmokeLog.Write("STOVE_BATCH progressTicks=" + progressTicks + " mapTickDelta=" + (Find.TickManager.TicksGame - batchStart) +
                " produced=" + (recoveryAfter - recoveryBefore) + " fuelLeft=" + stove.Comp_Refuelable.Fuel +
                " progress=" + stove.CurrentTargetPill_Progress + " max=" + stove.CurrentTargetPill_ProgressMax + " running=" + stove.IsStart);
            Check(recoveryAfter == recoveryBefore + 50, "native stove produces a full fifty-pill batch over " + progressTicks + " simulated ticks");
            Check(stove.Comp_Refuelable.Fuel > 1.7f && stove.Comp_Refuelable.Fuel < 2.2f,
                "native stove consumes about 60 fuel for a four-progress batch");

            var taiyinPill = Def("MX_TaiyinPill");
            stove.Action_ResetTargetPill(taiyinPill);
            stove.Action_AddRefineStuff(Make("MX_TaiyinPreparation"));
            Check(stove.CurrentTargetPill_StuffCount == 1 && stove.CurrentTargetPill_ProgressMax == 3600000f,
                "Taiyin takes one preparation and exactly one year");
            stove.CurrentTargetPill_Progress = 3599880f;
            stove.Comp_Refuelable.ConsumeFuel(stove.Comp_Refuelable.Fuel);
            stove.Action_UpdateAlstState();
            stoveTick.Invoke(stove, new object[] { 60 });
            Check(stove.CurrentTargetPill_Progress == 3599880f, "Taiyin progress pauses without fuel");
            int taiyinBefore = map.listerThings.ThingsOfDef(taiyinPill).Sum(t => t.stackCount);
            stove.Comp_Refuelable.Refuel(1f);
            stove.Action_UpdateAlstState();
            stoveTick.Invoke(stove, new object[] { 60 });
            Check(stove.CurrentTargetPill_Progress == 3599940f && map.listerThings.ThingsOfDef(taiyinPill).Sum(t => t.stackCount) == taiyinBefore,
                "Taiyin keeps refining before the exact year boundary");
            stoveTick.Invoke(stove, new object[] { 60 });
            Check(stove.CurrentTargetPill_StuffCount == 0 && map.listerThings.ThingsOfDef(taiyinPill).Sum(t => t.stackCount) == taiyinBefore + 1,
                "Taiyin produces one pill at the exact year boundary");
            stove.Destroy();

            // Actual UseItem job, not a direct service invocation.
            Stop(actor); var warming = Pill("Warming", 2); GenSpawn.Spawn(warming, Cell(-7, 0), map);
            Check(actor.jobs.TryTakeOrderedJob(JobMaker.MakeJob(DefDatabase<JobDef>.GetNamed("UseItem"), warming), JobTag.Misc), "UseItem order accepted");
            for (int i = 0; i < 120 && warming.stackCount == 2; i++) yield return 10;
            SmokeLog.Write("USE_STATE stack=" + warming.stackCount + " job=" + actor.CurJob + " usable=" + warming.TryGetComp<CompUsable>().CanBeUsedBy(actor));
            Check(warming.stackCount == 1 && ZombieMedicineService.Active(actor, DefDatabase<HediffDef>.GetNamed("MX_WarmingEffect")), "real UseItem job consumes one and applies warmth");

            // Actual feeding job and interrupted feeding.
            Move(actor, Cell(-2, 0)); Move(zombie, Cell(2, 0));
            Hold(zombie);
            var capacity = Pill("Capacity", 2); GenSpawn.Spawn(capacity, Cell(-1, 0), map);
            var feed = JobMaker.MakeJob(MXDefOf.MX_FeedMedicine, zombie, capacity); feed.count = 1;
            Check(actor.jobs.TryTakeOrderedJob(feed, JobTag.Misc), "feeding order accepted");
            for (int i = 0; i < 200 && !ZombieMedicineService.Active(zombie, MXDefOf.MX_CapacityEffect); i++) yield return 10;
            SmokeLog.Write("FEED_STATE job=" + actor.CurJob + " carried=" + actor.carryTracker.CarriedThing + " source=" + capacity.stackCount + " targetJob=" + zombie.CurJob);
            Check(ZombieMedicineService.Active(zombie, MXDefOf.MX_CapacityEffect), "real 120-tick feeding applies capacity");
            Check(capacity.stackCount == 1, "feeding takes exactly one from source stack");
            var purify = Pill("Purify", 2); GenSpawn.Spawn(purify, actor.Position, map);
            var interrupted = JobMaker.MakeJob(MXDefOf.MX_FeedMedicine, zombie, purify); interrupted.count = 1;
            actor.jobs.TryTakeOrderedJob(interrupted, JobTag.Misc);
            yield return 20; Stop(actor); yield return 150;
            Check(!ZombieMedicineService.Active(zombie, MXDefOf.MX_PurifyEffect), "interrupted feeding applies no effect");
            int purifyTotal = map.listerThings.ThingsOfDef(Def("MX_PurifyPill")).Sum(t => t.stackCount) + (actor.carryTracker.CarriedThing?.def == Def("MX_PurifyPill") ? actor.carryTracker.CarriedThing.stackCount : 0);
            Check(purifyTotal == 2, "interrupted feeding preserves both physical pills");

            // A reachable supply goes to the wearer before an external hauler.
            Move(actor, Cell(-12, -5)); Move(other, Cell(-8, -5));
            int previousHaulPriority = actor.workSettings.GetPriority(WorkTypeDefOf.Hauling);
            actor.workSettings.SetPriority(WorkTypeDefOf.Hauling, 1);
            var coolingDef = Def("MX_CoolingPill");
            GenSpawn.Spawn(Pill("Cooling", 4), Cell(-9, -5), map);
            policy.autoRefill = true;
            Check(policy.SetTarget(pendant, coolingDef, 2), "wearer-priority test target accepted");
            Check(PendantRestock.FindJob(other, pendant) == null, "automatic helper defers to an eligible wearer");
            Job selfRefill = new WorkGiver_RestockPendant().NonScanJob(actor);
            Check(selfRefill?.targetA.Thing == pendant && selfRefill.targetC.Pawn == actor,
                "hauling work giver selects the wearer's own refill");
            Check(actor.jobs.TryTakeOrderedJob(selfRefill, JobTag.Misc), "wearer can reserve and start its own refill");
            for (int i = 0; i < 100 && pendant.Count(coolingDef) < 2; i++) yield return 10;
            Check(pendant.Count(coolingDef) == 2, "wearer loads its own two pills");
            Stop(actor); Stop(other);
            actor.workSettings.SetPriority(WorkTypeDefOf.Hauling, 0);
            Check(policy.SetTarget(pendant, coolingDef, 4), "fallback test creates a new deficit");
            Check(PendantRestock.FindJob(other, pendant) != null, "helper can refill with wearer hauling disabled");
            policy.autoRefill = false;
            Check(policy.SetTarget(pendant, coolingDef, 0), "manual load test uses no refill target");
            // Away from the stack, the wearer must actually walk to complete the new order.
            Move(actor, Cell(-15, -5));
            Check(PendantRestock.FindJob(actor, pendant, coolingDef, 1) != null, "manual wearer can reach the supply");
            Check(PendantRestock.TryOrderLoadOne(pendant, coolingDef), "manual load one accepts the order");
            bool wearerOrdered = actor.CurJob?.def == MXDefOf.MX_LoadPendantOne &&
                actor.CurJob.targetC.Pawn == actor;
            foreach (QueuedJob queued in actor.jobs.jobQueue)
                wearerOrdered |= queued.job.def == MXDefOf.MX_LoadPendantOne && queued.job.targetC.Pawn == actor;
            Check(wearerOrdered, "manual load one orders the wearer first even with hauling disabled");
            for (int i = 0; i < 100 && pendant.Count(coolingDef) < 3; i++) yield return 10;
            Check(pendant.Count(coolingDef) == 3, "wearer loads one pill by manual request");
            actor.workSettings.SetPriority(WorkTypeDefOf.Hauling, previousHaulPriority);

            // Target reduced while a real carrier is en route.
            Stop(actor); Stop(other); Move(zombie, Cell(15, 0)); Move(actor, Cell(-15, 0));
            Hold(zombie);
            var zpolicy = Policy(zombie); zpolicy.autoRefill = true;
            Check(zpolicy.SetTarget(zp, Def("MX_RescuePill"), 12), "restock target twelve accepted");
            var source = Pill("Rescue", 12); GenSpawn.Spawn(source, Cell(-14, 0), map);
            var refill = PendantRestock.FindJob(actor, zp); Check(refill != null, "refill work finds supply");
            actor.jobs.TryTakeOrderedJob(refill, JobTag.Misc);
            for (int i = 0; i < 100 && actor.carryTracker.CarriedThing?.def != Def("MX_RescuePill"); i++) yield return 1;
            Check(actor.carryTracker.CarriedThing?.def == Def("MX_RescuePill"), "carrier picked up physical rescue pills");
            Check(PendantRestock.FindJob(other, zp) == null, "second carrier cannot create duplicate request");
            Check(zpolicy.SetTarget(zp, Def("MX_RescuePill"), 2), "lower target during transfer");
            for (int i = 0; i < 300 && zp.Count(Def("MX_RescuePill")) < 2; i++) yield return 10;
            Check(zp.Count(Def("MX_RescuePill")) == 2, "in-flight refill obeys reduced target");
            zpolicy.autoRefill = false;
            int rescueTotal = map.listerThings.ThingsOfDef(Def("MX_RescuePill")).Sum(t => t.stackCount) + zp.Count(Def("MX_RescuePill")) +
                (actor.carryTracker.CarriedThing?.def == Def("MX_RescuePill") ? actor.carryTracker.CarriedThing.stackCount : 0);
            Check(rescueTotal == 12, "lowered target preserves leftover carried stock");
            Move(other, Cell(13, 0));
            GenSpawn.Spawn(Pill("Purify", 2), Cell(14, 0), map);
            var loadOne = PendantRestock.FindJob(other, zp, Def("MX_PurifyPill"), 1);
            Check(loadOne != null && zpolicy.For(Def("MX_PurifyPill")).target == 0, "manual single load allowed at zero target and refill off");
            other.jobs.TryTakeOrderedJob(loadOne, JobTag.Misc);
            for (int i = 0; i < 150 && zp.Count(Def("MX_PurifyPill")) == 0; i++) yield return 10;
            Check(zp.Count(Def("MX_PurifyPill")) == 1, "manual single load transfers exactly one");

            // Native jump container: keep a pending emergency dose through despawn.
            Stop(zombie);
            var berserk = DefDatabase<MentalStateDef>.AllDefsListForReading.First(d => d.stateClass == typeof(MentalState_ZombieBerserk));
            Check(zombie.mindState.mentalStateHandler.TryStartMentalState(berserk, forceWake: true), "jump rescue starts owned berserk");
            zombie.TryGetComp<CompYinAndMalevolent>().Malevolent = 1000;
            zpolicy.autoUse = true; zpolicy.For(Def("MX_RescuePill")).mode = AutoMedicineMode.Conditional;
            for (int i = 0; i < 65 && zpolicy.pendingMedicine == null; i++) yield return 1;
            Check(zpolicy.pendingMedicine?.def == Def("MX_RescuePill"), "automatic rescue schedules before jump");
            int jumpDeliveryAt = zpolicy.deliveryAt;
            // A berserk zombie can start a native jump while the pending dose is scheduled.
            // Reuse its flight so the test never puts the pawn into two containers.
            var flyer = zombie.ParentHolder as PawnFlyer;
            if (flyer == null)
            {
                flyer = PawnFlyer.MakeFlyer(Def("Axolotl_MoveFlyer"), zombie, Cell(12, 0), null, null);
                GenSpawn.Spawn(flyer, Cell(15, 0), map);
            }
            // Extend only this test flight so its airborne interval covers delivery.
            AccessTools.Field(typeof(PawnFlyer), "ticksFlightTime").SetValue(flyer, 240);
            yield return 10;
            Check(!zombie.Spawned && zombie.ParentHolder == flyer && zpolicy.deliveryAt == jumpDeliveryAt, "jump keeps original rescue deadline");
            yield return Math.Max(1, jumpDeliveryAt - Find.TickManager.TicksGame + 2);
            Check(!zombie.Spawned && !zombie.InMentalState && zp.Count(Def("MX_RescuePill")) == 1, "airborne rescue consumes one and restores control");
            SmokeLog.Near(SmokeLog.RescueAtConsumption, 0f, "airborne rescue clears malice at consumption");
            zpolicy.autoUse = false;
            yield return 350; // Also let the ordinary-dose 300-tick gap expire.
            Check(zombie.Spawned && !zombie.InMentalState, "native landing retains recovered control");
            Hold(zombie);
            Check(PendantManager.Instance.Start(zp, zp.Contents.First(t => t.def == Def("MX_PurifyPill")), true).Accepted, "prepare nonflight removal cancellation");
            zombie.DeSpawn();
            yield return 1;
            Check(!PendantManager.Available(zombie) && zpolicy.pendingMedicine == null && zp.Count(Def("MX_PurifyPill")) == 1, "nonflight removal still cancels without consuming");
            GenSpawn.Spawn(zombie, Cell(12, 0), map);
            zombie.TryGetComp<CompYinAndMalevolent>().Malevolent = 500;

            // Native melee verb: natural hit/miss, real qi expenditure and native damage.
            Stop(actor); Stop(zombie); actor.drafter.Drafted = true;
            Move(actor, Cell(-2, 4)); Move(zombie, Cell(-1, 4));
            Hold(zombie);
            Equip("Axolotl_WindWrappingSword"); qi.IsChangeLotiWeaponMode = true; qi.Energy = qi.EnergyMax;
            Check(MedicineService.TryUse(Pill("Dispel"), actor).Accepted, "dispel enabled for native attacks");
            Observe(actor, zombie);
            // Passive qi costs also occur on a miss. Stop at the first actual sword hit.
            for (int i = 0; i < 12 && MeleeHits == 0; i++)
            {
                Move(zombie, Cell(-1, 4));
                Hold(zombie);
                actor.meleeVerbs.TryMeleeAttack(zombie, actor.equipment.Primary.TryGetComp<CompEquippable>().AllVerbs.First(v => v.IsMeleeAttack));
                yield return 200;
            }
            SmokeLog.Write("MELEE costs=" + Costs + " hits=" + MeleeHits + " dispels=" + DispelCalls + " amount=" + ActualDispel);
            Check(MeleeHits == 1 && Costs > 0 && DispelCalls == 1 && ActualDispel > 0, "native qi sword hit dispels once without duplicate damage hooks");

            // Real four-shot volley and actual travelling projectiles.
            Move(actor, Cell(-4, 5)); Move(zombie, Cell(4, 5));
            Hold(zombie);
            foreach (var h in zombie.health.hediffSet.hediffs.OfType<Hediff_Injury>().ToList()) zombie.health.RemoveHediff(h);
            Equip("Axolotl_MoeLotlCrossBow_Intermediate"); qi.Energy = qi.EnergyMax; qi.IsChangeLotiWeaponMode = true;
            yield return 240;
            Observe(actor, zombie);
            var ranged = actor.equipment.Primary.TryGetComp<CompEquippable>().PrimaryVerb;
            Check(ranged.TryStartCastOn(zombie, preventFriendlyFire: false), "native crossbow starts volley");
            yield return 240;
            SmokeLog.Write("RANGED costs=" + Costs + " hits=" + ProjectileHits + " dispels=" + DispelCalls + " amount=" + ActualDispel);
            Check(Costs > 0, "native volley spends qi");
            Check(ProjectileHits > 0 && DispelCalls == ProjectileHits, "paid volley dispels once per confirmed projectile hit");
            foreach (var h in zombie.health.hediffSet.hediffs.OfType<Hediff_Injury>().ToList()) zombie.health.RemoveHediff(h);
            Observe(actor, zombie); qi.IsChangeLotiWeaponMode = false;
            Check(ranged.TryStartCastOn(zombie, preventFriendlyFire: false), "ordinary volley starts"); yield return 240;
            Check(Costs == 0 && DispelCalls == 0, "ordinary volley never dispels");
            actor.drafter.Drafted = false; Stop(actor); Stop(zombie);

            // Physical container destruction and actual caravan membership.
            var dropped = (MedicinePendant)Make("MX_MedicinePendant"); var cooling = Pill("Cooling", 7); dropped.Load(cooling, 7);
            GenSpawn.Spawn(dropped, Cell(0, 8), map); int before = map.listerThings.ThingsOfDef(Def("MX_CoolingPill")).Sum(t => t.stackCount);
            dropped.Destroy(); Check(map.listerThings.ThingsOfDef(Def("MX_CoolingPill")).Sum(t => t.stackCount) == before + 7, "destroyed pendant releases stock exactly once");
            Clear(actor, "MX_RecoveryEffect"); policy.nextOrdinaryTick = 0; qi.Energy = 0;
            actor.DeSpawn(); var caravan = CaravanMaker.MakeCaravan(new[] { actor }, Faction.OfPlayer, map.Tile, true);
            Check(actor.IsCaravanMember(), "actor is in actual world caravan");
            int carried = pendant.Count(Def("MX_RecoveryPill")); policy.autoUse = true;
            yield return 200;
            Check(pendant.Count(Def("MX_RecoveryPill")) == carried - 1, "automatic recovery works during real caravan ticks");
            var grow = Make(MedicineCatalog.Growth); pendant.Load(grow, 1);
            Check(!MedicineCatalog.CanUse(grow, actor).Accepted, "native map-effect pill pauses in caravan");
            policy.autoUse = false;

            // Enter through the usable comp and accept the actual confirmation action.
            var unqualified = RMUtility.TryCreateZombie(DefDatabase<MutantDef>.GetNamed("RM_FlyingZombie"), faction: Faction.OfPlayer);
            GenSpawn.Spawn(unqualified, Cell(-2, -5), map);
            var lethalDose = Pill("Taiyin");
            GenSpawn.Spawn(lethalDose, Cell(-1, -5), map);
            lethalDose.TryGetComp<CompFeedMedicine>().TryStartUseJob(unqualified, unqualified);
            var confirmation = Find.WindowStack.WindowOfType<Dialog_MessageBox>();
            Check(confirmation?.buttonAAction != null, "flying zombie's self-dose shows a confirmation");
            confirmation.buttonAAction();
            confirmation.Close(false);
            for (int i = 0; i < 60 && !unqualified.Dead; i++) yield return 10;
            Check(unqualified.Dead && lethalDose.Destroyed, "confirmed self-dose runs the native job and consumes the lethal pill");
            SmokeLog.Write("FUNCTIONAL_SCENARIOS_FINISHED");
        }
    }
    [HarmonyPatch(typeof(AxolotlUtility.MoelotlEnergyUtility), nameof(AxolotlUtility.MoelotlEnergyUtility.DoEnergyCost))]
    internal static class ObserveFunctionalCost
    {
        private static void Postfix(Pawn pawn, float costAmount, bool __result)
        { if (pawn == FunctionalGame.ObservedAttacker && __result && costAmount > 0) FunctionalGame.Costs++; }
    }
    [HarmonyPatch(typeof(RMUtility), nameof(RMUtility.ChangeMalevolent), new[] { typeof(CompYinAndMalevolent), typeof(float), typeof(bool) })]
    internal static class ObserveFunctionalDispel
    {
        private static void Prefix(CompYinAndMalevolent comp, out float __state) => __state = comp.Malevolent;
        private static void Postfix(CompYinAndMalevolent comp, float num, float __state)
        {
            if (comp.Zombie == FunctionalGame.ObservedTarget && num == -10f)
            { FunctionalGame.DispelCalls++; FunctionalGame.ActualDispel += __state - comp.Malevolent; }
        }
    }
    [HarmonyPatch(typeof(Verb_MeleeAttackDamage), "ApplyMeleeDamageToTarget")]
    internal static class ObserveMeleeHit
    {
        private static void Prefix(Verb_MeleeAttackDamage __instance, LocalTargetInfo target)
        {
            if (FunctionalGame.ObservedAttacker != null && __instance.CasterPawn == FunctionalGame.ObservedAttacker &&
                target.Pawn == FunctionalGame.ObservedTarget) FunctionalGame.MeleeHits++;
        }
    }
    [HarmonyPatch(typeof(Projectile), "Impact")]
    internal static class ObserveFunctionalProjectileHit
    {
        private static void Prefix(Thing ___launcher, Thing hitThing, bool blockedByShield)
        {
            if (!blockedByShield && FunctionalGame.ObservedAttacker != null &&
                ___launcher == FunctionalGame.ObservedAttacker && hitThing == FunctionalGame.ObservedTarget)
                FunctionalGame.ProjectileHits++;
        }
    }
}
