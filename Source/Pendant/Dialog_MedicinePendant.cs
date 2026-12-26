using System.Collections.Generic;
using System.Linq;
using RimWorld;
using RigorMortis;
using UnityEngine;
using Verse;

namespace MoeLotlExpansion
{
    public sealed class Dialog_MedicinePendant : Window
    {
        private static readonly Color Panel = new Color32(31, 40, 44, 255);
        private static readonly Color Edge = new Color32(65, 82, 84, 255);
        private static readonly Color Ink = new Color32(235, 239, 233, 255);
        private static readonly Color Muted = new Color32(166, 185, 187, 255);
        private static readonly Color Jade = new Color32(139, 221, 192, 255);
        private static readonly Color Gold = new Color32(242, 201, 133, 255);
        private static readonly Color Highlight = new Color32(40, 69, 66, 255);
        private static readonly Color Track = new Color32(16, 23, 26, 255);
        private const int SlotCount = 6;
        private const float RowHeight = 68f;
        private const float BodyHeight = 468f;
        private readonly MedicinePendant pendant;
        private readonly List<ThingDef> slots = new List<ThingDef>();
        private readonly List<ThingDef> catalog;
        private static List<MedicinePolicy> clipboard;
        private static bool copiedUse, copiedRefill;
        private static int copiedGrowth;
        private int selected;
        private bool choosing;
        private string targetText;
        private Vector2 scroll, choicesScroll;
        public override Vector2 InitialSize
        {
            get
            {
                Pawn pawn = pendant.Wearer;
                float extra = pawn == null ? 0 : (pawn.Spawned ? 0 : 26) + (pawn.IsZombie(out _) ? 26 : 0);
                return new Vector2(1060f, 666f + extra);
            }
        }

        public Dialog_MedicinePendant(MedicinePendant pendant)
        {
            this.pendant = pendant;
            doCloseX = true;
            absorbInputAroundWindow = true;
            catalog = MedicineCatalog.All.OrderBy(d => d.label).ToList();
            if (pendant.Wearer != null && PendantManager.Instance != null)
                RefreshSlots(PendantManager.Instance.For(pendant.Wearer));
        }

        private void RefreshSlots(PawnMedicinePolicy policy)
        {
            slots.Clear();
            slots.AddRange(pendant.Contents.Select(t => t.def).Distinct());
            foreach (var entry in policy.entries.Where(e => e.target > 0 || e.mode != AutoMedicineMode.Off))
                if (!slots.Contains(entry.medicine) && slots.Count < SlotCount) slots.Add(entry.medicine);
            foreach (var medicine in policy.selectedSlots.Where(MedicineCatalog.Allowed))
                if (!slots.Contains(medicine) && slots.Count < SlotCount) slots.Add(medicine);
            while (slots.Count < SlotCount) slots.Add(null);
            Select(0);
        }

        private void Select(int index)
        {
            selected = index;
            choosing = slots[index] == null;
            choicesScroll = Vector2.zero;
            targetText = null;
            GUI.FocusControl(null);
        }

        private static void Reject(string key = "MX_TargetInvalid") =>
            Messages.Message(key.Translate(), MessageTypeDefOf.RejectInput, false);

        public override void DoWindowContents(Rect rect)
        {
            Pawn pawn = pendant.Wearer;
            if (pawn == null || PendantManager.Instance == null)
            {
                Widgets.Label(rect, "MX_WearToConfigure".Translate());
                return;
            }
            var policy = PendantManager.Instance.For(pawn);
            if (slots.Count == 0) RefreshSlots(policy);
            var malice = pawn.TryGetComp<CompYinAndMalevolent>();
            bool zombie = malice != null && pawn.IsZombie(out _);
            float height = 626f + (!pawn.Spawned ? 26f : 0f) + (zombie ? 26f : 0f);
            float width = Mathf.Max(940f, rect.width - (height > rect.height ? 18f : 0f));
            var oldColor = GUI.color;
            var oldFont = Text.Font;
            var oldAnchor = Text.Anchor;
            bool oldWrap = Text.WordWrap;
            Widgets.BeginScrollView(rect, ref scroll, new Rect(0f, 0f, width, height));
            try
            {
                Text.Font = GameFont.Small;
                Text.Anchor = TextAnchor.MiddleLeft;
                Text.WordWrap = false;
                float split = width - 366f;
                DrawHeader(width, pawn, policy);
                DrawStock(split, pawn, policy);
                var inspector = new Rect(split + 14f, 90f, 352f, BodyHeight);
                Widgets.DrawBoxSolidWithOutline(inspector, Panel, Edge);
                if (choosing) DrawCatalog(inspector.ContractedBy(14f), policy);
                else DrawInspector(inspector.ContractedBy(16f), policy);
                float y = 566f;
                if (!pawn.Spawned)
                {
                    Label(new Rect(6f, y, width - 12f, 24f), "MX_TravelPaused".Translate(), Gold);
                    y += 26f;
                }
                if (zombie)
                {
                    string status = "MX_MaliceStatus".Translate(malice.Malevolent.ToString("0"), malice.MalevolentCapacity.ToString("0"),
                        (malice.MalevolentCapacity * (ZombieMedicineService.Active(pawn, MXDefOf.MX_PurifyEffect) ? 0.8f : 1f)).ToString("0"),
                        ZombieMedicineService.GatherAmount(pawn).ToString("0"));
                    Label(new Rect(6f, y, width - 12f, 24f), status, Jade);
                    y += 26f;
                }
                DrawFooter(width, y + 12f, policy);
            }
            finally
            {
                Widgets.EndScrollView();
                GUI.color = oldColor;
                Text.Font = oldFont;
                Text.Anchor = oldAnchor;
                Text.WordWrap = oldWrap;
            }
        }

        private void DrawHeader(float width, Pawn pawn, PawnMedicinePolicy policy)
        {
            Widgets.DrawBoxSolid(new Rect(0, 0, width, 76), Panel);
            Widgets.DrawBoxSolid(new Rect(0, 0, 3, 76), Gold);
            Widgets.ThingIcon(new Rect(10, 4, 68, 68), pendant, scale: 1.45f);
            float mid = width - 590f;
            Label(new Rect(84, 7, mid - 96, 34), "MX_OpenPendant".Translate() + "  ·  " + pawn.LabelShort, Ink,
                TextAnchor.MiddleLeft, GameFont.Medium);
            var quality = PendantQuality.QualityOf(pendant);
            Label(new Rect(85, 40, mid - 96, 26), "MX_PendantProtection".Translate(
                PendantQuality.ShieldCapacity(quality), PendantQuality.DamageReductionPercent(quality)), Gold);
            TooltipHandler.TipRegion(new Rect(0, 0, 80, 76), "MX_PendantManualHelp".Translate());
            int kinds = pendant.Contents.Select(t => t.def).Distinct().Count();
            Label(new Rect(mid, 12, 238, 26), "MX_BagCapacity".Translate(pendant.Total, kinds), Ink);
            Meter(new Rect(mid, 46, 230, 7), pendant.Total / 60f, Jade);
            Toggle(new Rect(width - 322, 18, 142, 40), "MX_AutoUse".Translate(), ref policy.autoUse);
            Toggle(new Rect(width - 170, 18, 142, 40), "MX_AutoRefill".Translate(), ref policy.autoRefill);
        }

        private void DrawStock(float width, Pawn pawn, PawnMedicinePolicy policy)
        {
            int missing = policy.entries.Sum(e => Mathf.Max(0, e.target - pendant.Count(e.medicine)));
            Label(new Rect(6, 85, 169, 33), "MX_BagTitle".Translate(), Ink, TextAnchor.MiddleLeft, GameFont.Medium);
            Label(new Rect(7, 115, 169, 23), "MX_BagMissing".Translate(missing), missing > 0 ? Gold : Muted);
            Label(new Rect(width - 396, 93, 100, 40), "MX_BagStockHeading".Translate(), Muted, TextAnchor.MiddleCenter);
            Label(new Rect(width - 305, 93, 116, 40), "MX_ColumnMode".Translate(), Muted, TextAnchor.MiddleCenter);
            if (Button(new Rect(width - 138, 95, 138, 34), "MX_RefillNow".Translate(), true, missing > 0))
                policy.manualRefill = true;
            for (int i = 0; i < SlotCount; i++)
            {
                Rect row = new Rect(0, 146 + i * RowHeight, width, RowHeight - 5);
                bool current = i == selected;
                var med = slots[i];
                var selectRect = new Rect(0, row.y, med == null ? width : width - 185, row.height);
                var background = current ? Highlight : Panel;
                if (Mouse.IsOver(selectRect)) background = Color.Lerp(background, Jade, 0.09f);
                Widgets.DrawBoxSolid(row, background);
                if (current) Widgets.DrawBoxSolid(new Rect(0, row.y, 4, row.height), Jade);
                if (Widgets.ButtonInvisible(selectRect)) Select(i);
                float y = row.y;
                if (med == null)
                {
                    Label(new Rect(11, y, 48, row.height), "+", current ? Jade : Muted, TextAnchor.MiddleCenter, GameFont.Medium);
                    Label(new Rect(70, y, width - 80, row.height), "MX_BagEmpty".Translate(i + 1), Muted);
                    continue;
                }
                var entry = policy.For(med);
                int count = pendant.Count(med);
                bool low = count < entry.target;
                Widgets.ThingIcon(new Rect(9, y + 5, 53, 53), med, scale: med.defName.StartsWith("MX_") ? 1.55f : 1f);
                float nameWidth = width - 458;
                Label(new Rect(70, y + 6, nameWidth, 26), med.LabelCap, Ink);
                string state = Status(pawn, med, policy);
                Label(new Rect(70, y + 31, nameWidth, 23), state.Length > 0 ? state : "MX_BagIdle".Translate().ToString(),
                    state.Length > 0 ? Jade : Muted);
                float amountX = width - 381;
                var stockColor = low ? Gold : Ink;
                Label(new Rect(amountX, y + 9, 70, 25), count + " / " + (entry.target > 0 ? entry.target.ToString() : "—"), stockColor, TextAnchor.MiddleCenter);
                Meter(new Rect(amountX, y + 42, 70, 4), entry.target > 0 ? (float)count / entry.target : 0f, low ? Gold : Jade);
                Label(new Rect(amountX + 76, y, 116, row.height), ModeText(med, entry.mode),
                    policy.autoUse && entry.mode != AutoMedicineMode.Off ? Jade : Muted, TextAnchor.MiddleCenter);
                TooltipHandler.TipRegion(selectRect, med.LabelCap + "   " + "MX_BagStock".Translate(count, entry.target) +
                    "\n" + state + "\n" + ("MX_Condition_" + med.defName).Translate());
                if (Button(new Rect(width - 182, y + 14, 82, 35), "MX_UseNow".Translate(), true, count > 0))
                {
                    Select(i);
                    var item = pendant.Contents.First(t => t.def == med);
                    var report = PendantManager.Instance.Start(pendant, item, true);
                    if (!report.Accepted) Messages.Message(report.Reason ?? "MX_InvalidTarget".Translate().ToString(), MessageTypeDefOf.RejectInput, false);
                }
                if (Button(new Rect(width - 93, y + 14, 82, 35), "MX_LoadOne".Translate()))
                {
                    Select(i);
                    if (!PendantRestock.TryOrderLoadOne(pendant, med)) Reject("MX_NoRestockPath");
                }
            }
        }

        private static string Status(Pawn pawn, ThingDef med, PawnMedicinePolicy policy)
        {
            if (policy.pendingMedicine?.def == med) return "MX_BagSending".Translate();
            if (med.defName == MedicineCatalog.Pearl && policy.pearlPaused) return "MX_PearlPaused".Translate();
            if (med.defName == "MX_GatherPill" && policy.gatherPausedUntil > Find.TickManager.TicksGame) return "MX_GatherPaused".Translate();
            if (med.GetModExtension<MedicineExtension>()?.effect is HediffDef effect &&
                pawn.health.hediffSet.GetFirstHediffOfDef(effect) is Hediff_TimedMedicine timed)
            {
                if (timed is Hediff_CombatMedicine combat && combat.IsFatigued)
                    return "MX_CombatFatigue".Translate() + " " + timed.LabelInBrackets;
                if (med.defName == "MX_RecoveryPill") return "MX_BagCooldown".Translate(timed.LabelInBrackets);
                return timed.LabelInBrackets;
            }
            int remaining = PendantManager.EffectRemaining(pawn, med);
            return remaining > 0 ? "MX_RemainingHours".Translate((remaining / 2500f).ToString("0.0")).ToString() : "";
        }

        private void DrawCatalog(Rect r, PawnMedicinePolicy policy)
        {
            ThingDef old = slots[selected];
            Label(new Rect(r.x, r.y, r.width - 90, 32), "MX_ChooseMedicine".Translate(), Jade);
            if (old != null && Button(new Rect(r.xMax - 80, r.y, 80, 32), "Cancel".Translate()))
            {
                choosing = false;
                return;
            }
            var options = catalog.Where(m => !slots.Contains(m)).ToList();
            float cell = (r.width - 22) / 2;
            var outer = new Rect(r.x, r.y + 46, r.width, r.height - 92);
            Widgets.BeginScrollView(outer, ref choicesScroll, new Rect(0, 0, r.width - 16, (options.Count + 1) / 2 * 49));
            try
            {
                for (int i = 0; i < options.Count; i++)
                {
                    var med = options[i];
                    var box = new Rect(i % 2 * (cell + 6), i / 2 * 49, cell, 44);
                    Widgets.DrawBoxSolid(box, Mouse.IsOver(box) ? Highlight : Track);
                    Widgets.ThingIcon(new Rect(box.x + 2, box.y + 2, 40, 40), med, scale: med.defName.StartsWith("MX_") ? 1.4f : 1f);
                    Label(new Rect(box.x + 44, box.y, cell - 46, 44), med.LabelCap, Ink);
                    TooltipHandler.TipRegion(box, med.description + "\n" + ("MX_Condition_" + med.defName).Translate());
                    if (Widgets.ButtonInvisible(box)) { Replace(med, policy); return; }
                }
            }
            finally { Widgets.EndScrollView(); }
            if (old == null)
                Label(new Rect(r.x, r.yMax - 38, r.width, 38), "MX_BagChooseHint".Translate(), Muted);
            else if (Button(new Rect(r.x, r.yMax - 34, r.width, 34), "MX_EmptySlot".Translate()))
                Replace(null, policy);
        }

        private void Replace(ThingDef med, PawnMedicinePolicy policy)
        {
            ThingDef old = slots[selected];
            if (old != null)
            {
                if (pendant.Count(old) > 0 || policy.For(old).target > 0) { Reject("MX_ClearSlotFirst"); return; }
                policy.For(old).mode = AutoMedicineMode.Off;
            }
            slots[selected] = med;
            policy.selectedSlots = slots.Where(s => s != null).ToList();
            Select(selected);
        }

        private static string ModeText(ThingDef medicine, AutoMedicineMode mode) =>
            MedicineCatalog.ManualOnly(medicine) ? "MX_ManualOnly".Translate() : ("MX_Mode" + mode).Translate();

        private void DrawInspector(Rect r, PawnMedicinePolicy policy)
        {
            var med = slots[selected];
            var entry = policy.For(med);
            float x = r.x, y = r.y, w = r.width;
            Widgets.ThingIcon(new Rect(x - 4, y, 68, 68), med, scale: med.defName.StartsWith("MX_") ? 1.55f : 1f);
            Label(new Rect(x + 72, y + 1, w - 158, 34), med.LabelCap, Ink, TextAnchor.MiddleLeft, GameFont.Medium);
            Label(new Rect(x + 73, y + 36, w - 74, 25), "MX_BagStock".Translate(pendant.Count(med), entry.target), Jade);
            if (Button(new Rect(r.xMax - 80, y + 3, 80, 31), "MX_BagChange".Translate()))
            {
                if (pendant.Count(med) > 0 || entry.target > 0) Reject("MX_ClearSlotFirst");
                else { choosing = true; choicesScroll = Vector2.zero; }
            }
            Paragraph(new Rect(x, y + 75, w, 88), EffectSummary(med), med.description);
            Widgets.DrawBoxSolid(new Rect(x, y + 172, w, 1), Edge);
            Label(new Rect(x, y + 182, w, 25), "MX_ColumnRefillTarget".Translate(), Ink);
            Label(new Rect(x + 132, y + 182, w - 132, 25), "MX_BagTargetSum".Translate(policy.entries.Sum(e => e.target)), Muted, TextAnchor.MiddleRight);
            float controls = y + 215;
            if (targetText == null) targetText = entry.target.ToString();
            bool minus = Button(new Rect(x, controls, 43, 34), "−", false, entry.target > 0);
            targetText = Widgets.TextField(new Rect(x + 49, controls, 88, 34), targetText);
            bool plus = Button(new Rect(x + 143, controls, 43, 34), "+", false, entry.target < 25);
            bool apply = Button(new Rect(x + 196, controls, w - 196, 34), "MX_Set".Translate(), true);
            if (minus || plus || apply)
            {
                int n = entry.target + (plus ? 1 : -1);
                if ((apply && !int.TryParse(targetText, out n)) || !policy.SetTarget(pendant, med, n)) Reject();
                targetText = entry.target.ToString();
            }

            Label(new Rect(x, y + 266, w, 25), "MX_ColumnMode".Translate(), Ink);
            if (!policy.autoUse && !MedicineCatalog.ManualOnly(med))
                Label(new Rect(x + 110, y + 266, w - 110, 25), "MX_BagMasterOff".Translate(), Gold, TextAnchor.MiddleRight);
            if (MedicineCatalog.ManualOnly(med))
                Label(new Rect(x, y + 299, w, 34), "MX_ManualOnly".Translate(), Muted);
            else
            {
                int modes = MedicineCatalog.Maintainable(med) ? 3 : 2;
                float step = (w + 4) / modes;
                for (int i = 0; i < modes; i++)
                {
                    var mode = (AutoMedicineMode)i;
                    if (Button(new Rect(x + i * step, y + 299, step - 4, 34), ModeText(med, mode), entry.mode == mode))
                    {
                        entry.mode = mode;
                        if (med.defName == MedicineCatalog.Pearl && mode != AutoMedicineMode.Off) policy.pearlPaused = false;
                    }
                }
            }
            Label(new Rect(x, y + 349, w, 25), "MX_BagCondition".Translate(), Jade);
            Paragraph(new Rect(x, y + 377, w, 59), ("MX_Condition_" + med.defName).Translate());
        }

        private void DrawFooter(float width, float y, PawnMedicinePolicy policy)
        {
            Widgets.DrawBoxSolid(new Rect(0, y - 10, width, 1), Edge);
            Label(new Rect(5, y, 263, 36), "MX_GrowthTarget".Translate(policy.growthTarget), Muted);
            if (Button(new Rect(270, y, 35, 36), "−", false, policy.growthTarget > 0)) policy.growthTarget--;
            if (Button(new Rect(311, y, 35, 36), "+", false, policy.growthTarget < 5)) policy.growthTarget++;
            if (Button(new Rect(width - 523, y, 116, 36), "MX_CopyPolicy".Translate()))
            {
                clipboard = policy.entries.Select(e => new MedicinePolicy { medicine = e.medicine, target = e.target, mode = e.mode }).ToList();
                copiedUse = policy.autoUse; copiedRefill = policy.autoRefill; copiedGrowth = policy.growthTarget;
                Messages.Message("MX_BagCopied".Translate(), MessageTypeDefOf.TaskCompletion, false);
            }
            if (Button(new Rect(width - 400, y, 116, 36), "MX_PastePolicy".Translate(), false, clipboard != null))
            {
                var copy = new PawnMedicinePolicy();
                foreach (var e in clipboard)
                {
                    if (!copy.SetTarget(pendant, e.medicine, e.target)) { Reject(); return; }
                    copy.For(e.medicine).mode = e.mode;
                }
                policy.entries = copy.entries;
                policy.autoUse = copiedUse; policy.autoRefill = copiedRefill; policy.growthTarget = copiedGrowth;
                policy.selectedSlots.Clear();
                RefreshSlots(policy);
                policy.selectedSlots = slots.Where(s => s != null).ToList();
            }
            if (Button(new Rect(width - 263, y, 116, 36), "MX_Unload".Translate(), false, pendant.Total > 0))
                Find.WindowStack.Add(Dialog_MessageBox.CreateConfirmation("MX_BagConfirmUnload".Translate(pendant.Total), () =>
                {
                    if (pendant.Destroyed || pendant.Wearer != policy.pawn) return;
                    policy.CancelDelivery();
                    pendant.Unload();
                }));
            if (Button(new Rect(width - 126, y, 126, 36), "Close".Translate(), true)) Close();
        }

        private static void Meter(Rect rect, float fraction, Color tint)
        {
            Widgets.DrawBoxSolid(rect, Track);
            rect.width *= Mathf.Clamp01(fraction);
            if (rect.width > 0) Widgets.DrawBoxSolid(rect, tint);
        }

        private static void Toggle(Rect rect, string text, ref bool enabled)
        {
            Widgets.DrawBoxSolidWithOutline(rect, enabled ? Highlight : Track, Mouse.IsOver(rect) ? Jade : Edge);
            Label(new Rect(rect.x + 11, rect.y, rect.width - 52, rect.height), text, enabled ? Jade : Ink);
            var track = new Rect(rect.xMax - 43, rect.y + 11, 32, 18);
            Widgets.DrawBoxSolid(track, enabled ? Jade : Edge);
            Widgets.DrawBoxSolid(new Rect(track.x + (enabled ? 16 : 2), track.y + 2, 14, 14), enabled ? Track : Muted);
            TooltipHandler.TipRegion(rect, "MX_PendantDefaults".Translate());
            if (Widgets.ButtonInvisible(rect)) enabled = !enabled;
        }

        private static bool Button(Rect rect, string text, bool accent = false, bool enabled = true)
        {
            bool hover = enabled && Mouse.IsOver(rect);
            Color fill = !enabled ? Track : accent ? Highlight : new Color32(47, 58, 63, 255);
            if (hover) fill = Color.Lerp(fill, Ink, 0.12f);
            Widgets.DrawBoxSolidWithOutline(rect, fill, hover ? Ink : accent && enabled ? Jade : Edge);
            Label(rect, text, !enabled ? Muted : accent ? Jade : Ink, TextAnchor.MiddleCenter);
            return enabled && Widgets.ButtonInvisible(rect);
        }

        // The final paragraph of our pills is the practical effect. Keep the
        // full story in the tooltip and leave other mods' descriptions intact.
        private static string EffectSummary(ThingDef med)
        {
            string full = med.description ?? string.Empty;
            if (!med.defName.StartsWith("MX_")) return full;
            int split = full.LastIndexOf("\n\n", System.StringComparison.Ordinal);
            return split < 0 ? full : full.Substring(split + 2);
        }

        private static void Paragraph(Rect rect, string value, string tooltip = null)
        {
            Text.WordWrap = true;
            Text.Anchor = TextAnchor.UpperLeft;
            GUI.color = Muted;
            if (Text.CalcHeight(value, rect.width) > rect.height) Text.Font = GameFont.Tiny;
            Widgets.Label(rect, value);
            TooltipHandler.TipRegion(rect, tooltip ?? value);
            Text.Font = GameFont.Small;
            Text.WordWrap = false;
            Text.Anchor = TextAnchor.MiddleLeft;
            GUI.color = Color.white;
        }

        private static void Label(Rect rect, string value, Color color, TextAnchor anchor = TextAnchor.MiddleLeft, GameFont font = GameFont.Small)
        {
            Text.Anchor = anchor;
            Text.Font = font;
            GUI.color = color;
            if (font == GameFont.Small && Text.CalcSize(value).x > rect.width) Text.Font = GameFont.Tiny;
            if (Text.CalcSize(value).x > rect.width)
            {
                TooltipHandler.TipRegion(rect, value);
                value = value.Truncate(rect.width);
            }
            Widgets.Label(rect, value);
            Text.Anchor = TextAnchor.MiddleLeft;
            Text.Font = GameFont.Small;
            GUI.color = Color.white;
        }
    }
}
