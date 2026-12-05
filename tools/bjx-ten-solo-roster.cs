using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Text.RegularExpressions;

internal enum BjxTenSoloRole { Unknown, Tank, Heal, Damage, Other }

internal sealed class BjxTenSoloCard
{
    internal string Name;
    internal string Level;
    internal BjxTenSoloRole Role;
    internal bool Loaned, Selected, Deployed, DetailsReadable;
    internal int? Stamina;
    internal BjxLoginText Target;
    internal string Key { get { return Name + (Loaned ? "/单人" : "/结交"); } }
    internal bool RetainOnly { get { return !Loaned && !Stamina.HasValue && Selected && Deployed; } }
    internal bool Available { get { return Loaned || Stamina > 0 || RetainOnly; } }
}

internal interface IBjxPartyNameEvidence { void ExpectParty(string role,string[] companions); }

internal sealed partial class BjxTenSoloFrame
{
    internal BjxLoginText ConfirmRoster, CloseRoster, PartyTab, QuestTab;
    internal BjxLoginText UnsubmittedRosterClose;
    internal int? SelectionCount;
    internal bool RosterReadable, RosterSlotsReadable;
    internal readonly List<BjxTenSoloCard> RosterCards = new List<BjxTenSoloCard>();
    internal readonly Dictionary<string,int> RosterAnchors = new Dictionary<string,int>();
    internal readonly HashSet<string> RosterFullCards = new HashSet<string>();
    internal string[] ActiveParty;
    internal bool FullLivePartyVisible;
}

internal static partial class BjxTenSoloTask
{
    private const int RosterScrollLimit = 20;
    private const int RosterWaitSeconds = 12;
    private static readonly string[] TankPriority = { "岳仲山", "康宴别", "茸茸" };
    private static readonly string[] HealPriority = { "赵灵儿", "阮闲舟", "温辞秋", "年小熊" };
    // Order in the game's 喝茶结交 list, starting at its far right. A name here
    // still needs the current summon card's crossed swords and owned stamina.
    private static readonly string[] ReverseTeaOrder = { "何其鲜", "姜棠", "赵灵儿", "李逍遥", "卫庄", "盖聂",
        "白鹊", "贺闲", "月嘉禾", "李星云", "唐小珂", "康宴别", "岳仲山", "沈剑心", "沐晴柔" };

    private static string PrepareLeiyuRoster(IBjxTenSoloUi ui, BjxTenSoloFrame instance, string character,
        bool refresh, out string[] companions)
    {
        ui.CardStep(DungeonActivity.Roster);
        companions = null;
        bool usedShortcuts = instance.Summon == null;
        BjxTenSoloFrame page = OpenLeiyuRoster(ui, instance, character);
        if (page == null) return CloseLeiyuRoster(ui, "无法读全召请面板的侠客、职责和体力");
        page = ScrollToRosterTop(ui, page);
        if (page == null) return CloseLeiyuRoster(ui, "无法确认召请名单起点");

        var pages = new List<BjxTenSoloFrame> { page };
        while (pages.Count <= RosterScrollLimit)
        {
            BjxTenSoloFrame next = ScrollLeiyuRoster(ui, page, true);
            if (next == null) return CloseLeiyuRoster(ui, "无法连续读全召请名单");
            if (SameRosterViewport(next, page)) break;
            if (pages.Any(seen => SameRosterViewport(seen, next)))
                return CloseLeiyuRoster(ui, "召请名单重复，无法确认名单末尾");
            pages.Add(next);
            page = next;
        }
        if (pages.Count > RosterScrollLimit) return CloseLeiyuRoster(ui, "召请名单超过可核对的滚动范围");
        var allHeaders = new HashSet<string>(pages.SelectMany(view => view.RosterAnchors.Keys));
        if (!allHeaders.SetEquals(pages.SelectMany(view => view.RosterFullCards)))
            return CloseLeiyuRoster(ui, "名单内有侠客只见姓名，未见完整职责及体力");

        BjxTenSoloCard[] distinctCards = pages.SelectMany(view => view.RosterCards)
            .GroupBy(card => card.Key).Select(group => group.First()).ToArray();
        if (distinctCards.Count(card => card.Selected) != page.SelectionCount)
            return CloseLeiyuRoster(ui, "绿色预选标记和预选人数无法对应");

        List<BjxTenSoloCard> desired;
        string missing = SelectLeiyuRoster(distinctCards, out desired);
        if (missing != null) return CloseLeiyuRoster(ui, missing);
        var expected = new HashSet<string>(desired.Select(card => card.Key));
        var duplicates = new HashSet<string>(distinctCards.GroupBy(card => card.Name)
            .Where(group => group.Count() > 1).Select(group => group.Key));
        var unresolvedCopies = new HashSet<string>(desired.Where(card => duplicates.Contains(card.Name) && !(card.Selected && card.Deployed))
            .Select(card => card.Key));
        companions = desired.Select(card => card.Name).ToArray();
        bool changed = distinctCards.Any(card => card.Selected != expected.Contains(card.Key));
        if (desired.Any(card => card.RetainOnly) && (refresh || changed || unresolvedCopies.Count > 0))
            return CloseLeiyuRoster(ui, "已出战侠客未读到体力，只能核实并沿用同一满员阵容");
        if (!changed && !refresh && unresolvedCopies.Count == 0)
        {
            ui.Click(page.CloseRoster);
            if (usedShortcuts) CloseLeiyuShortcutPanel(ui, character);
            string verification = VerifyLeiyuParty(ui, character, companions);
            if (verification == null) return null;
            if (verification != LeiyuPartyMissing) return verification;
            instance = WaitFor(ui, frame => frame.PartyTab != null && frame.Character == character);
            return instance == null ? verification : PrepareLeiyuRoster(ui, instance, character, true, out companions);
        }

        if (changed)
        {
            page = ApplyLeiyuRoster(ui, pages, expected, distinctCards);
            if (page == null) return CloseLeiyuRoster(ui, "无法核对助战卡选择变更，未提交召请");
        }
        if (page.SelectionCount != 9 || page.ConfirmRoster == null)
            return CloseLeiyuRoster(ui, "无法确认九位预选侠客，未提交召请");
        ui.Log("BJX 十人单刷已选满九位侠客，提交召请：" + String.Join("、", companions));
        ui.Click(page.ConfirmRoster);
        if (usedShortcuts) CloseLeiyuShortcutPanel(ui, character);
        if (unresolvedCopies.Count > 0 && !VerifyLeiyuCopies(ui, character, unresolvedCopies))
            return "无法确认同名侠客中所选卡片已出战";
        return VerifyLeiyuParty(ui, character, companions);
    }

    private static BjxTenSoloFrame OpenLeiyuRoster(IBjxTenSoloUi ui, BjxTenSoloFrame instance, string character)
    {
        BjxLoginText summon = instance.Summon;
        if (summon == null)
        {
            BjxTenSoloFrame shortcuts = OpenLeiyuShortcutPanel(ui, instance, character);
            if (shortcuts == null || shortcuts.PanelSummon == null) return null;
            summon = shortcuts.PanelSummon;
        }
        ui.Click(summon);
        return WaitFor(ui, frame => frame.RosterReadable, RosterWaitSeconds);
    }

    private static bool VerifyLeiyuCopies(IBjxTenSoloUi ui, string character, HashSet<string> copies)
    {
        // The actual party shows names only. For replacements of the same name,
        // reopen the summon list and require 已出战 on the requested copy.
        BjxTenSoloFrame instance = WaitFor(ui, frame => frame.CloseRoster == null && frame.PartyTab != null &&
            frame.Character == character, RosterWaitSeconds);
        if (instance == null) return false;
        BjxTenSoloFrame page = OpenLeiyuRoster(ui, instance, character);
        if (page != null) page = ScrollToRosterTop(ui, page);
        for (int step = 0; page != null && step < RosterScrollLimit; step++)
        {
            copies.ExceptWith(page.RosterCards.Where(card => card.Selected && card.Deployed).Select(card => card.Key));
            if (copies.Count == 0) break;
            BjxTenSoloFrame next = ScrollLeiyuRoster(ui, page, true);
            if (next == null || SameRosterViewport(page, next)) break;
            page = next;
        }
        CloseLeiyuRoster(ui, "");
        if (instance.Summon == null) CloseLeiyuShortcutPanel(ui, character);
        return copies.Count == 0;
    }

    private static string SelectLeiyuRoster(BjxTenSoloCard[] cards, out List<BjxTenSoloCard> desired)
    {
        desired = new List<BjxTenSoloCard>();
        BjxTenSoloCard tank = TankPriority.Select(name => cards.FirstOrDefault(card => card.Available &&
            card.Role == BjxTenSoloRole.Tank && card.Name == name)).FirstOrDefault(card => card != null);
        if (tank == null) return "坦克缺位，岳仲山、康宴别、茸茸均未确认可召请";
        desired.Add(tank);

        BjxTenSoloCard mu = cards.FirstOrDefault(card => card.Available &&
            card.Role == BjxTenSoloRole.Heal && card.Name == "沐晴柔");
        if (mu != null) desired.Add(mu);
        int otherHealers = mu == null ? 3 : 1;
        BjxTenSoloCard[] heals = HealPriority.Select(name => cards.FirstOrDefault(card => card.Available &&
            card.Role == BjxTenSoloRole.Heal && card.Name == name)).Where(card => card != null).Take(otherHealers).ToArray();
        if (heals.Length != otherHealers)
            return "治疗缺位，" + (mu == null ? "沐晴柔未确认可召请，" : "已选沐晴柔，") +
                "顺位治疗仅有 " + heals.Length + "/" + otherHealers + " 位可召请";
        desired.AddRange(heals);

        BjxTenSoloCard[] damage = cards.Where(card => card.Role == BjxTenSoloRole.Damage && card.Available).ToArray();
        var occupied = new HashSet<string>(desired.Select(card => card.Name));
        int needed = 9 - desired.Count;
        BjxTenSoloCard[] attackers = ReverseTeaOrder.Select(name => damage.FirstOrDefault(card => !card.Loaned && card.Name == name))
            .Where(card => card != null).Concat(damage).Where(card => occupied.Add(card.Name)).Take(needed).ToArray();
        if (attackers.Length != needed) return "输出缺位，仅有 " + attackers.Length + "/" + needed + " 位可召请";
        desired.AddRange(attackers);
        return null;
    }

    private static BjxTenSoloFrame ScrollToRosterTop(IBjxTenSoloUi ui, BjxTenSoloFrame page)
    {
        for (int step = 0; step < RosterScrollLimit; step++)
        {
            BjxTenSoloFrame next = ScrollLeiyuRoster(ui, page, false);
            if (next == null || SameRosterViewport(next, page)) return next;
            page = next;
        }
        return null;
    }

    private static BjxTenSoloFrame ScrollLeiyuRoster(IBjxTenSoloUi ui, BjxTenSoloFrame page, bool down,
        Func<BjxTenSoloFrame,bool> editPage = null)
    {
        ui.ScrollRoster(down);
        ui.Delay(750);
        return WaitFor(ui, frame => (editPage == null ? frame.RosterReadable : editPage(frame)) && frame.SelectionCount == page.SelectionCount &&
            (SameRosterViewport(frame, page) || OverlappingRosterScroll(page, frame, down)), RosterWaitSeconds);
    }

    private static bool SameRosterViewport(BjxTenSoloFrame first, BjxTenSoloFrame second)
    {
        return first.RosterCards.Select(c => c.Key).SequenceEqual(second.RosterCards.Select(c => c.Key)) &&
            first.RosterAnchors.Count == second.RosterAnchors.Count && first.RosterAnchors.All(p =>
                second.RosterAnchors.ContainsKey(p.Key) && Math.Abs(second.RosterAnchors[p.Key] - p.Value) <= 3);
    }

    private static bool OverlappingRosterScroll(BjxTenSoloFrame before, BjxTenSoloFrame after, bool down)
    {
        var deltas = before.RosterAnchors.Where(pair => after.RosterAnchors.ContainsKey(pair.Key))
            .Select(pair => (pair.Value - after.RosterAnchors[pair.Key]) * (down ? 1 : -1)).ToArray();
        return deltas.Length > 0 && deltas.Min() >= 4 && deltas.Max() - deltas.Min() <= 8 && deltas.Max() <= 340;
    }

    private static BjxTenSoloFrame ApplyLeiyuRoster(IBjxTenSoloUi ui, List<BjxTenSoloFrame> pages, HashSet<string> desired,
        BjxTenSoloCard[] original)
    {
        BjxTenSoloFrame page = pages[pages.Count - 1];
        var known = original.ToDictionary(card => card.Key);
        var selected = new HashSet<string>(original.Where(card => card.Selected).Select(card => card.Key));
        Func<BjxTenSoloFrame,bool> editPage = frame => frame.RosterSlotsReadable && frame.SelectionCount == selected.Count &&
            frame.RosterCards.All(card => known.ContainsKey(card.Key) && known[card.Key].Level == card.Level &&
                (card.Role == BjxTenSoloRole.Unknown || known[card.Key].Role == card.Role) && card.Selected == selected.Contains(card.Key));
        // A drag may settle between rows. Edit from new card locations on each pass.
        foreach (bool selecting in new[] { false, true })
        {
            bool atEnd = false;
            for (int step = 0; step <= RosterScrollLimit; step++)
            {
                page = EditLeiyuRosterPage(ui, page, desired, selected, selecting);
                if (page == null) return null;
                // Each change above verified its card identity, green badge, and exact count.
                if (selecting && page.SelectionCount==9 && page.ConfirmRoster!=null && selected.SetEquals(desired))
                    return page;
                var next = ScrollLeiyuRoster(ui, page, selecting,editPage);
                if (next == null) return null;
                atEnd = SameRosterViewport(page, next);
                page = next;
                if (atEnd) break;
            }
            if (!atEnd || (!selecting && selected.Except(desired).Any())) return null;
        }
        return selected.SetEquals(desired) ? page : null;
    }

    private static BjxTenSoloFrame EditLeiyuRosterPage(IBjxTenSoloUi ui, BjxTenSoloFrame page, HashSet<string> desired,
        HashSet<string> selected, bool select)
    {
        string[] keys = page.RosterCards.Where(card => desired.Contains(card.Key) == select && card.Selected != select)
            .Select(card => card.Key).ToArray();
        foreach (string key in keys)
        {
            BjxTenSoloCard card = page.RosterCards.SingleOrDefault(candidate => candidate.Key == key);
            if (card == null || card.Selected == select) return null;
            // A later complete viewport can verify this particular card before it is clicked.
            if (!card.DetailsReadable) continue;
            if (select && (!card.Available || page.SelectionCount == 9)) return null;
            ui.Click(card.Target);
            BjxTenSoloFrame previous = page;
            page = WaitFor(ui, frame => ConfirmedRosterToggle(previous, frame, card, select), RosterWaitSeconds);
            if (page == null) return null;
            if (select) selected.Add(key); else selected.Remove(key);
        }
        return page;
    }

    internal static bool ConfirmedRosterToggle(BjxTenSoloFrame before, BjxTenSoloFrame after,
        BjxTenSoloCard target, bool select)
    {
        if ((!after.RosterReadable && !after.RosterSlotsReadable) || !before.SelectionCount.HasValue || target.Selected == select ||
            after.SelectionCount != before.SelectionCount.Value + (select ? 1 : -1) ||
            before.RosterCards.Count == 0 || before.RosterCards.Count != after.RosterCards.Count) return false;
        // A swipe can still settle after a tap. Only complete cards have a verified identity and selection badge.
        int shift = after.RosterCards[0].Target.Y - before.RosterCards[0].Target.Y;
        if (Math.Abs(shift) > 12) return false;
        bool foundTarget = false;
        for (int i = 0; i < before.RosterCards.Count; i++)
        {
            BjxTenSoloCard oldCard = before.RosterCards[i], newCard = after.RosterCards[i];
            bool isTarget = oldCard.Key == target.Key;
            if (oldCard.Key != newCard.Key || oldCard.Level != newCard.Level ||
                (isTarget || (oldCard.Role != BjxTenSoloRole.Unknown && newCard.Role != BjxTenSoloRole.Unknown)) && oldCard.Role != newCard.Role ||
                oldCard.Target.X != newCard.Target.X || Math.Abs(newCard.Target.Y - oldCard.Target.Y - shift) > 3 ||
                newCard.Selected != (isTarget ? select : oldCard.Selected)) return false;
            foundTarget |= isTarget;
        }
        return foundTarget;
    }

    private static string CloseLeiyuRoster(IBjxTenSoloUi ui, string reason)
    {
        BjxTenSoloFrame panel = WaitFor(ui, frame => frame.CloseRoster != null || frame.DungeonExit != null);
        if (panel != null && panel.CloseRoster != null) ui.Click(panel.CloseRoster);
        return reason;
    }

    private const string LeiyuPartyMissing = "无法确认满员，队伍面板须显示本人及所选九位仍有生命的实际出战侠客";

    private static bool IsLeiyuParty(BjxTenSoloFrame frame, string character, string[] companions)
    {
        return companions!=null && companions.Length==9 && frame.ActiveParty != null && frame.ActiveParty.Length==10 &&
            frame.ActiveParty[0] == character && frame.ActiveParty.Distinct().Count()==10 &&
            new HashSet<string>(frame.ActiveParty.Skip(1)).SetEquals(companions);
    }

    private static string VerifyLeiyuParty(IBjxTenSoloUi ui, string character, string[] companions)
    {
        var evidence=ui as IBjxPartyNameEvidence;
        if (evidence!=null) evidence.ExpectParty(character,companions);
        BjxTenSoloFrame instance = WaitFor(ui, frame => frame.CloseRoster == null && frame.PartyTab != null && frame.Character == character,
            RosterWaitSeconds);
        if (instance == null) return CloseLeiyuRoster(ui, "无法确认召请结束并返回秘境界面");
        ui.Click(instance.PartyTab);
        BjxTenSoloFrame party = WaitFor(ui, frame => IsLeiyuParty(frame, character, companions), RosterWaitSeconds);
        if (party != null) ui.Log("BJX 十人单刷队伍面板已确认本人和九位所选侠客实际出战");
        BjxTenSoloFrame panel = party ?? WaitFor(ui, frame => frame.QuestTab != null && frame.Character == character);
        if (panel != null) ui.Click(panel.QuestTab);
        return party == null ? LeiyuPartyMissing : null;
    }
}

internal static partial class BjxTenSoloVision
{
    private static readonly Regex RosterTitle = new Regex(@"\A请确认需要召请的侠客\s*[(（]([0-9])\s*/\s*9[)）]?\z");
    private static readonly Regex RosterName = new Regex(@"\A[Xx+?？￥¥]?([\u4e00-\u9fff]{2,4})\s*([1-9][0-9]{0,2})级\s*[1-9]?\z");
    private static readonly Regex ClippedRosterName = new Regex(@"\A[Xx+?？￥¥]?([\u4e00-\u9fff])\s*([1-9][0-9]{0,2})级\s*[1-9C]?\z");
    private static readonly Regex MissingRosterLevel = new Regex(@"\A[Xx+?？￥¥]?([\u4e00-\u9fff]{2,4})\s*级\z");
    private static readonly Regex Stamina = new Regex(@"\A体?\s*(0|[1-9][0-9]{0,2}|[12][0-9]{3}|3000)\s*/\s*3000\z");
    private static readonly Regex PowerWithDeploymentSeal = new Regex(@"\A[1-9][0-9]{1,3}([0-9])出战\z");
    private static readonly Regex PartyTitle = new Regex(@"\A(?:[1-9]|1[0-9]|2[0-5])\s*/\s*25\z");
    private static readonly Regex PartyName = new Regex(@"\A[\p{L}\p{N}·]{1,16}\z");

    internal static void RecheckRosterName(BjxLoginFrame frame, Func<int, int, int, IEnumerable<BjxLoginText>> read,
        Func<int, int, int, IEnumerable<BjxLoginText>> enlarged = null)
    {
        if (!IsRosterPage(frame)) return;
        foreach (var word in frame.Texts.ToArray())
        {
            bool trailingMark = word.Text.EndsWith("级C",StringComparison.Ordinal);
            bool trailingDot = word.Text.EndsWith("级.", StringComparison.Ordinal);
            string title = trailingMark || trailingDot ? word.Text.Substring(0,word.Text.Length - 1) : word.Text;
            var name = RosterName.Match(title);
            var clippedName = name.Success ? Match.Empty : ClippedRosterName.Match(word.Text);
            var missingLevel = name.Success || clippedName.Success ? Match.Empty : MissingRosterLevel.Match(title);
            if (!name.Success && !clippedName.Success && !missingLevel.Success) continue;
            int col = (word.X - 108) / 250, top = RosterRowOffset(word);
            if (col < 0 || col > 6 || !Inside(frame, word, col * 250 + 108, 180, col * 250 + 310, 845)) continue;
            if (missingLevel.Success)
            {
                string level = null;
                for (int scan=0; scan<2; scan++)
                {
                    int x=col*250+(scan==0?145:149), y=top+191, width=scan==0?144:149;
                    var hits=read(x,y,width).Where(t=>Inside(frame,t,x,y,x+width,y+47)).Take(2).ToArray();
                    var actual=hits.Length==1?RosterName.Match(hits[0].Text):Match.Empty;
                    if (!actual.Success || actual.Groups[1].Value!=missingLevel.Groups[1].Value) break;
                    if (scan==0) level=actual.Groups[2].Value;
                    else if (actual.Groups[2].Value==level) word.Text=actual.Groups[1].Value+level+"级";
                }
                continue;
            }
            if (trailingDot)
            {
                // A selected card's number badge can read as a dot after the level.
                if (name.Success)
                {
                    string fullName = name.Groups[1].Value, level = name.Groups[2].Value;
                    if (CrossReadRosterName(read, col, top, level, frame, excludeSelectionBadge: true) == fullName ||
                        (fullName.Length == 2 && ShortRosterTitleMatches(frame, read, col, top, fullName + level + "级")))
                        word.Text = title;
                }
                continue;
            }
            if (clippedName.Success)
            {
                string fragment = clippedName.Groups[1].Value, level = clippedName.Groups[2].Value;
                string confirmed = CrossReadRosterName(read,col,top,level);
                if (confirmed == null && enlarged != null) confirmed = CrossReadRosterName(enlarged,col,top,level,frame);
                if (confirmed != null && (confirmed.StartsWith(fragment,StringComparison.Ordinal) ||
                    confirmed.EndsWith(fragment,StringComparison.Ordinal)))
                    word.Text = confirmed + clippedName.Groups[2].Value + "级";
                continue;
            }
            string full = name.Groups[1].Value, candidate;
            if (full == "鹤羽") candidate = "鹊羽";
            else if (full == "院归云") candidate = "阮归云";
            else if (trailingMark) candidate = full;
            else continue;
            // Pictograms beside the name affected these readings in Baidi and Jiulao. Check the name without the pictogram.
            var narrow = read(col * 250 + 149, top + 191, 148).ToArray();
            // A card badge can split the first glyph off the name. Reopen the same
            // crop four pixels to the left only when the remaining name and level match.
            string clipped = full.Substring(1) + name.Groups[2].Value + "级";
            if (narrow.Count(t => !Regex.IsMatch(t.Text, @"\A[1-9]\z")) == 1 && narrow.Any(t => t.Text == clipped))
                narrow = read(col * 250 + 145, top + 191, 152).ToArray();
            var matches = narrow.Select(t => RosterName.Match(t.Text))
                .Where(m => m.Success && m.Groups[2].Value == name.Groups[2].Value &&
                    (m.Groups[1].Value == candidate || m.Groups[1].Value == full)).ToArray();
            if (matches.Length != 1)
            {
                string confirmed = CrossReadRosterName(read,col,top,name.Groups[2].Value);
                if (confirmed == full || confirmed == candidate) word.Text = confirmed + name.Groups[2].Value + "级";
                else frame.Texts.Remove(word);
            }
            else word.Text = matches[0].Groups[1].Value == candidate ? title.Replace(full,candidate) : title;
        }
    }

    private static bool ShortRosterTitleMatches(BjxLoginFrame frame, Func<int,int,int,IEnumerable<BjxLoginText>> read,
        int column, int top, string title)
    {
        // Both crops end before the green selection number on a two-character name.
        int left = column * 250;
        Func<int,int,int,bool> matches = (x,y,width) => {
            var hits = read(x,y,width).Take(2).ToArray();
            return hits.Length == 1 && hits[0].Text == title && Inside(frame,hits[0],x,y,x+width,y+47);
        };
        return matches(left+147,top+191,108) && matches(left+148,top+193,103);
    }

    private static string CrossReadRosterName(Func<int,int,int,IEnumerable<BjxLoginText>> read,int col,int top,string level,
        BjxLoginFrame bounds = null, bool excludeSelectionBadge = false)
    {
        string confirmed = null;
        for (int i=0;i<2;i++)
        {
            int x=col*250+149+i*2, y=top+189-i, w=148-i*2;
            if (i == 1 && excludeSelectionBadge)
            {
                // Keep the first name glyph inside the crop and the green number to its right outside.
                x = col * 250 + 146;
                w = 142;
            }
            var words = read(x,y,w).Where(t => !Regex.IsMatch(t.Text,@"\A[1-9]\z")).ToArray();
            if (words.Length != 1) return null;
            if (bounds != null && !Inside(bounds,words[0],x,y,x+w,y+47)) return null;
            if (excludeSelectionBadge && i == 1 && words[0].Text == confirmed + level + "级.") return confirmed;
            var match = RosterName.Match(words[0].Text);
            if (!match.Success || match.Groups[2].Value != level) return null;
            string name = match.Groups[1].Value;
            if (confirmed != null && confirmed != name) return null;
            confirmed = name;
        }
        return confirmed;
    }

    private static BjxLoginText FindRosterTitle(BjxLoginFrame frame)
    {
        var title=FindRaid(frame,RosterTitle,664,92,1180,170);
        if (title==null || title.Text.EndsWith(")") || title.Text.EndsWith("）")) return title;
        // Scrolling can hide the final parenthesis from OCR while the digit and /9 remain intact.
        if (Find(frame,"全部召回",685,941,900,1023)==null || Find(frame,"确认召请",1030,943,1215,1023)==null)
            return null;
        return title;
    }
    internal static bool IsRosterPage(BjxLoginFrame frame) { return FindRosterTitle(frame)!=null; }

    internal static bool HasOwnedStaminaIcon(Bitmap image, int left, int top)
    {
        // Blue diamond to the left of an owned card's stamina; the loan cards show the red banner instead.
        Color a = image.GetPixel(left+125,top+470), b = image.GetPixel(left+139,top+461);
        return a.B - a.R >= 38 && a.B - a.G >= 14 && b.B - b.R >= 38 && b.B - b.G >= 14 &&
            !RedFlag(image.GetPixel(left+126,top+248));
    }

    internal static void RecheckRosterStamina(BjxLoginFrame frame, Func<int,int,int,int,IEnumerable<BjxLoginText>> read,
        Func<int,int,bool> owned, Func<int,int,bool> selected = null)
    {
        if (!IsRosterPage(frame)) return;
        foreach (var label in frame.Texts.Where(t => RosterName.IsMatch(t.Text) && Inside(frame,t,108,180,1812,845)).ToArray())
        {
            int col = (label.X - 108) / 250, left = col * 250, top = RosterRowOffset(label);
            if (col >= 7 || top+196 < 182 || top+486 > 845 || label.X+label.Width > left+310) continue;
            bool own = owned(left,top), green = selected != null && selected(left,top);
            if (!own && !green) continue;
            if (Find(frame,"已出战",left+184,top+404,left+313,top+487) == null)
            {
                var stamp = read(left+195,top+411,108,52).Where(t => t.Text == "已出战" && Inside(frame,t,left+184,top+404,left+313,top+487)).ToArray();
                if (stamp.Length == 1) frame.Texts.Add(stamp[0]);
                else if (stamp.Length == 0 && green)
                {
                    // The tilted seal can merge with stamina or extend below the first crop.
                    // Confirm the complete seal twice on this selected card, including loaned copies.
                    var wideWords = read(left+195,top+416,110,64).ToArray();
                    var wide = wideWords.Where(t => t.Text == "已出战" && Inside(frame,t,left+195,top+416,left+305,top+480)).ToArray();
                    if (wide.Length == 0 && own)
                    {
                        // The gold stamp overlaps the white four-digit stamina on some owned cards.
                        var upper = read(left+200,top+408,105,49).ToArray();
                        wide = upper.Where(t => t.Text == "已出战" &&
                            Inside(frame,t,left+200,top+408,left+305,top+457)).ToArray();
                        if (wide.Length == 0)
                        {
                            var merged = OwnedDeploymentSeal(frame,left,top,wideWords,upper);
                            if (merged != null) frame.Texts.Add(merged);
                        }
                    }
                    if (wide.Length == 1)
                    {
                        var tight = read(left+205,top+420,98,55).Where(t => t.Text == "已出战" && Inside(frame,t,left+205,top+420,left+303,top+475)).ToArray();
                        if (tight.Length == 1) frame.Texts.Add(tight[0]);
                    }
                }
            }
            if (!own) continue;
            if (FindRaid(frame,Stamina,left+108,top+432,left+313,top+494) != null) continue;
            var line = read(left+147,top+455,158,32).ToArray();
            var narrow = line.Where(t => Stamina.IsMatch(t.Text) && Inside(frame,t,left+108,top+432,left+313,top+494)).ToArray();
            if (narrow.Length == 1) { frame.Texts.Add(narrow[0]); continue; }
            if (green && line.Length == 1 && Inside(frame,line[0],left+147,top+455,left+305,top+487) &&
                Regex.IsMatch(line[0].Text,@"\A[1-3][0-9]{3}[0-9]3000\z"))
            {
                // The diagonal seal may turn the slash into a digit. Verify both numbers independently on this card.
                string amount = line[0].Text.Substring(0,4);
                if (Int32.Parse(amount) <= 3000 &&
                    RosterNumberMatches(frame,read,left+148,top+456,72,28,amount) &&
                    RosterNumberMatches(frame,read,left+151,top+455,68,30,amount) &&
                    RosterNumberMatches(frame,read,left+229,top+455,70,28,"3000"))
                {
                    frame.Texts.Add(new BjxLoginText { Window=frame.Window, Text=amount+"/3000", X=left+148,Y=top+455,Width=155,Height=28 });
                    continue;
                }
            }
            // Numeric text can expand on the right as stamina recovers. Both independent crops belong to this card.
            for (int digits = 4; digits >= 1; digits--)
            {
                int shift = (digits-4) * 17;
                var number = read(left+148,top+451,72+shift,37).ToArray();
                int amount;
                if (number.Length != 1 || number[0].Text.Length != digits || !Regex.IsMatch(number[0].Text,@"\A(?:0|[1-9][0-9]{0,3})\z") ||
                    !Int32.TryParse(number[0].Text,out amount) || amount > 3000 || !Inside(frame,number[0],left+148,top+451,left+220+shift,top+488)) continue;
                var maximum = read(left+231+shift,top+453,72,31).ToArray();
                if (maximum.Length != 1 || maximum[0].Text != "3000" || !Inside(frame,maximum[0],left+231+shift,top+453,left+303+shift,top+484)) continue;
                frame.Texts.Add(new BjxLoginText { Window=frame.Window, Text=number[0].Text+"/3000", X=left+148,Y=top+455,Width=155,Height=28 });
                break;
            }
        }
    }

    private static BjxLoginText OwnedDeploymentSeal(BjxLoginFrame frame, int left, int top,
        BjxLoginText[] wide, BjxLoginText[] upper)
    {
        // The battle-power row read "1206出战", the upper crop "6已出战",
        // and the wider crop isolated "出战". All three boxes must belong to this selected owned card.
        var power = FindRaid(frame,PowerWithDeploymentSeal,left+108,top+400,left+313,top+480);
        if (power == null || upper.Length != 1 || upper[0].Text != PowerWithDeploymentSeal.Match(power.Text).Groups[1].Value + "已出战" ||
            !Inside(frame,upper[0],left+200,top+408,left+305,top+457)) return null;
        var suffix = wide.Where(t => t.Text == "出战" && Inside(frame,t,left+195,top+416,left+305,top+480)).ToArray();
        if (suffix.Length != 1) return null;
        int x = suffix[0].X + suffix[0].Width/2, y = suffix[0].Y + suffix[0].Height/2;
        if (x < upper[0].X || x >= upper[0].X + upper[0].Width ||
            y < upper[0].Y || y >= upper[0].Y + upper[0].Height) return null;
        return new BjxLoginText { Window=frame.Window,Text="已出战",X=upper[0].X,Y=upper[0].Y,
            Width=upper[0].Width,Height=upper[0].Height };
    }

    private static bool RosterNumberMatches(BjxLoginFrame frame, Func<int,int,int,int,IEnumerable<BjxLoginText>> read,
        int x, int y, int width, int height, string expected)
    {
        var hits = read(x,y,width,height).Take(2).ToArray();
        return hits.Length == 1 && hits[0].Text == expected && Inside(frame,hits[0],x,y,x+width,y+height);
    }

    private static bool RosterCloseGlyph(Bitmap image)
    {
        // The upper right arm of the blue-white X has a hollow centre. The gaps
        // between the four arms stay dark even against the roster backdrop.
        return image.Width==1920 && image.Height==1080 &&
            Bright(image,1835,34) && Bright(image,1848,37) && Bright(image,1833,54) && Bright(image,1854,53) &&
            !Bright(image,1845,30) && !Bright(image,1844,56) && !Bright(image,1826,43) && !Bright(image,1862,43);
    }

    private static void AnalyzeSummonRoster(Bitmap image, BjxLoginFrame words, BjxTenSoloFrame result)
    {
        BjxLoginText title = FindRosterTitle(words);
        if (title == null) return;
        result.CloseRoster = Point(words, "关闭召请", 1842, 47);
        var confirmButtons = words.Texts.Where(t => t.Text == "确认召请" &&
            (Inside(words, t, 865, 943, 1055, 1023) || Inside(words, t, 1030, 943, 1215, 1023))).Take(2).ToArray();
        if (confirmButtons.Length == 1) result.ConfirmRoster = confirmButtons[0];
        result.SelectionCount = RosterTitle.Match(title.Text).Groups[1].Value[0] - '0';
        if (confirmButtons.Length==1 && Inside(words,confirmButtons[0],1030,943,1215,1023) &&
            Find(words,"全部召回",685,941,900,1023)!=null && RosterCloseGlyph(image) &&
            !words.Texts.Any(t=>Inside(words,t,475,365,1450,930) &&
                (t.Text=="取消" || t.Text=="确定" || t.Text=="确认")))
            result.UnsubmittedRosterClose=result.CloseRoster;
        // Only the first viewport aligns to fixed rows. The game scrolls freely and can clip cards at either edge.
        var labels = words.Texts.Where(t => Inside(words, t, 108, 180, 1812, 844) && RosterName.IsMatch(t.Text) &&
            t.X + t.Width <= 310 + 250 * ((t.X - 108) / 250)).ToArray();
        if (labels.Length == 0) return;
        var offsets = labels.Select(RosterRowOffset).OrderBy(v => v).ToArray();
        int seed = offsets[0];
        var phases = offsets.Select(v => v - 334 * (int)Math.Round((v - seed) / 334.0)).OrderBy(v => v).ToArray();
        if (phases[phases.Length - 1] - phases[0] > 10) return;
        int rowStart = phases[phases.Length / 2];
        for (int top = rowStart - 334; top + 195 <= 845; top += 334)
        {
            if (top + 230 < 180) continue;
            bool complete = top + 196 >= 182 && top + 486 <= 845, gap = false;
            var rowLabels = labels.Where(t => Math.Abs(RosterRowOffset(t)-top) <= 10).ToArray();
            int iconTop = complete ? RosterRoleRowOffset(image, top, rowLabels.Select(t => (t.X-108)/250).Distinct()) : top;
            for (int col = 0; col < 7; col++)
            {
                int left = col * 250;
                // Bind the same title boxes used to locate the row by their centre. A role emblem can make
                // a valid name box taller (阮归云 in 一之窟 extended to y=240) without shifting its row.
                var cellLabels = rowLabels.Where(t => (t.X-108)/250 == col).Take(2).ToArray();
                if (cellLabels.Length>1) return;
                BjxLoginText label = cellLabels.FirstOrDefault();
                string anchor = null;
                if (label != null)
                {
                    var match = RosterName.Match(label.Text);
                    anchor = col + "/" + match.Groups[1].Value + "/" + match.Groups[2].Value;
                    if (result.RosterAnchors.ContainsKey(anchor)) return;
                    result.RosterAnchors[anchor] = top;
                }
                if (!complete) continue;
                BjxTenSoloRole role = ReadRosterRole(image, left, iconTop);
                if (label == null && RoleInk(image, left, top, 122, 202, 150, 229) < 40)
                {
                    gap = true;
                    continue;
                }
                if (label == null || gap) return;
                string name = RosterName.Match(label.Text).Groups[1].Value;
                bool loaned = RedFlag(image.GetPixel(left + 126, top + 241)) &&
                    RedFlag(image.GetPixel(left + 126, top + 248)) && RedFlag(image.GetPixel(left + 126, top + 255));
                BjxLoginText stamina = loaned ? null : FindRaid(words, Stamina, left + 108, top + 432, left + 313, top + 494);
                bool selected = GreenSelection(image,left,top);
                bool deployed = Find(words, "已出战", left+184,top+404,left+313,top+487) != null;
                if (!loaned && stamina == null && !HasOwnedStaminaIcon(image,left,top)) return;
                int? remainingStamina = stamina == null ? (int?)null : Int32.Parse(Stamina.Match(stamina.Text).Groups[1].Value);
                // Even if a depleted card dims its role icon, its visible zero
                // stamina conclusively excludes it from the available roster.
                bool details = (loaned || stamina != null || (selected && deployed)) &&
                    (role != BjxTenSoloRole.Unknown || remainingStamina == 0);
                if (details) result.RosterFullCards.Add(anchor);
                result.RosterCards.Add(new BjxTenSoloCard {
                    Name = name, Role = role, Loaned = loaned, Selected = selected, Deployed = deployed,
                    Level = RosterName.Match(label.Text).Groups[2].Value, Stamina = remainingStamina, DetailsReadable = details,
                    Target = Point(words, name, left + 207, top + 340)
                });
            }
        }
        result.RosterSlotsReadable = result.RosterCards.Count > 0 &&
            result.RosterCards.Select(card => card.Key).Distinct().Count() == result.RosterCards.Count;
        result.RosterReadable = result.RosterSlotsReadable && result.RosterCards.All(card => card.DetailsReadable);
    }

    private static int RosterRowOffset(BjxLoginText label)
    {
        int offset = label.Y + label.Height / 2 - 215;
        int aligned = (int)Math.Round(offset / 334.0) * 334;
        return Math.Abs(offset - aligned) <= 4 ? aligned : offset;
    }

    internal static int RosterRoleRowOffset(Bitmap image, int top, IEnumerable<int> columns)
    {
        if (top % 334 == 0) return top;
        var visible = columns.ToArray();
        int bestVotes = 0, bestOffset = top;
        // Focus adds a white outline outside the card. Read the common neutral border under the row's labels.
        for (int offset = top-3; offset <= top+3; offset++)
        {
            int votes = 0;
            foreach (int col in visible)
            {
                int edges = 0;
                int left = col * 250;
                for (int x = left+128; x <= left+288; x += 16)
                {
                    Color a = image.GetPixel(x,offset+197), b = image.GetPixel(x,offset+198);
                    if (Math.Min(b.R,Math.Min(b.G,b.B)) >= 230) continue;
                    if (Math.Abs(a.R-b.R)+Math.Abs(a.G-b.G)+Math.Abs(a.B-b.B) >= 90) edges++;
                }
                if (edges >= 8) votes++;
            }
            if (votes > bestVotes) { bestVotes = votes; bestOffset = offset; }
            else if (votes > 0 && votes == bestVotes) bestOffset = top;
        }
        return bestOffset;
    }

    private static BjxTenSoloRole ReadRosterRole(Bitmap image, int left, int top)
    {
        // The helmet has a filled crown, the heart has wide upper lobes, and
        // crossed swords have separated upper tips and both lower handles.
        int crown = RoleInk(image, left, top, 133, 202, 139, 208);
        int baseCenter = RoleInk(image, left, top, 133, 220, 139, 226);
        if (crown >= 12 && baseCenter >= 18) return BjxTenSoloRole.Tank;
        int leftLobe = RoleInk(image, left, top, 122, 208, 133, 214);
        int rightLobe = RoleInk(image, left, top, 139, 208, 150, 214);
        if (leftLobe >= 30 && rightLobe >= 30 && baseCenter >= 10) return BjxTenSoloRole.Heal;
        int tips = RoleInk(image, left, top, 122, 202, 150, 208);
        int leftHandle = RoleInk(image, left, top, 122, 220, 133, 226);
        int rightHandle = RoleInk(image, left, top, 139, 220, 150, 226);
        if (tips >= 8 && leftHandle >= 12 && rightHandle >= 12 && baseCenter <= 11)
            return BjxTenSoloRole.Damage;
        // The noncombat lotus icon has a blank top band and spread lower petals.
        if (tips <= 5 && leftHandle >= 12 && rightHandle >= 12 && baseCenter <= 10)
            return BjxTenSoloRole.Other;
        return BjxTenSoloRole.Unknown;
    }

    private static int RoleInk(Bitmap image, int left, int top, int x1, int y1, int x2, int y2)
    {
        int matches = 0;
        for (int y = y1; y < y2; y++)
            for (int x = x1; x < x2; x++)
            {
                Color pixel = image.GetPixel(left + x, top + y);
                if (pixel.R >= 155 && pixel.G >= 192 && pixel.B >= 205 && pixel.G - pixel.R >= 8 && pixel.B + 7 >= pixel.G)
                    matches++;
            }
        return matches;
    }

    private static bool RedFlag(Color pixel)
    {
        return pixel.R >= 145 && pixel.R - pixel.G >= 52 && pixel.R - pixel.B >= 52;
    }

    internal static bool GreenSelection(Bitmap image, int left, int top)
    {
        int matches = 0;
        for (int y = 198; y < 222; y += 4)
            for (int x = 259; x < 291; x += 4)
            {
                Color color = image.GetPixel(left + x, top + y);
                if (color.G >= 88 && color.G - color.R >= 24 && color.G - color.B >= 13) matches++;
            }
        return matches >= 16;
    }

    internal static void RecheckPartyNames(Bitmap image, BjxLoginFrame words,
        Func<int,int,int,int,IEnumerable<BjxLoginText>> read, Func<int,int,int,int,IEnumerable<BjxLoginText>> enlarged = null,
        ISet<string> expected = null, Func<bool,IEnumerable<BjxLoginText>> whiteNames = null)
    {
        var count = FindRaid(words, PartyTitle, 21, 321, 83, 370);
        if (count == null || count.Text.Replace(" ", "") != "10/25" ||
            Find(words,"1~3",95,159,186,206) == null || Find(words,"全部",280,159,369,207) == null) return;
        for (int i = 0; i < 10; i++)
        {
            int x = 93 + 94 * (i % 2), y = 238 + 52 * (i / 2);
            var label = FindRaid(words,PartyName,x-3,y-7,x+95,y+18);
            if (label == null)
            {
                // Background red names can extend a party label beyond the card's right edge.
                var merged = words.Texts.Where(t => Inside(words,t,x-3,y-7,x+150,y+18) && t.X <= x+8 &&
                    t.X+t.Width > x+95 && PartyName.IsMatch(t.Text)).Take(2).ToArray();
                if (merged.Length == 1) label = merged[0];
            }
            if (expected!=null && (label==null || !expected.Contains(label.Text)))
            {
                Color hp=image.GetPixel(x+(i%2==0?9:12),y+16);
                if (hp.R<35 && hp.G>=115 && hp.B-hp.G>=45)
                {
                    Func<BjxLoginText,bool> onCard=t=>Inside(words,t,x-3,y-7,x+95,y+18) && PartyName.IsMatch(t.Text);
                    var name1=read(x-3,y-7,83,23).Where(onCard).ToArray();
                    var name2=read(x,y-5,75,21).Where(onCard).ToArray();
                    if (whiteNames!=null && (name1.Length!=1 || name2.Length!=1 || name1[0].Text!=name2[0].Text ||
                        !expected.Contains(name1[0].Text)))
                    {
                        name1=whiteNames(false).Where(onCard).ToArray();
                        name2=whiteNames(true).Where(onCard).ToArray();
                    }
                    if (name1.Length==1 && name2.Length==1 && name1[0].Text==name2[0].Text && expected.Contains(name1[0].Text))
                    {
                        words.Texts.RemoveAll(t=>onCard(t) || t==label);
                        words.Texts.Add(name1[0]);
                        continue;
                    }
                }
            }
            if (label == null) continue;
            // White name glyphs are drawn over the translucent card. Dim world text
            // behind it can extend an OCR token without extending the actual name.
            int first = -1, last = -1;
            for (int col = x; col < x + 92; col++)
            {
                int ink = 0;
                for (int row = y - 3; row < y + 11; row++)
                {
                    Color pixel = image.GetPixel(col,row);
                    int dim = Math.Min(pixel.R, Math.Min(pixel.G,pixel.B));
                    int bright = Math.Max(pixel.R, Math.Max(pixel.G,pixel.B));
                    if (dim >= 175 && bright - dim <= 45 && ++ink == 2) break;
                }
                if (ink < 2) continue;
                if (first < 0) first = col;
                last = col;
            }
            if (first < 0 || first > x+7 || last-first < 12 || label.X+label.Width-last < 12) continue;
            Func<BjxLoginText,bool> coversInk = t => PartyName.IsMatch(t.Text) &&
                Inside(words,t,x-3,y-7,last+5,y+18) && t.X <= first+4 && t.X+t.Width >= last-4;
            var wide = read(x-3,y-7,last+4-(x-3),22).Where(coversInk).ToArray();
            var tight = read(x-1,y-7,last+5-(x-1),21).Where(coversInk).ToArray();
            if (enlarged != null && (wide.Length != 1 || tight.Length != 1 || wide[0].Text != tight[0].Text))
            {
                wide = enlarged(x-4,y-9,last+7-(x-4),26).Where(coversInk).ToArray();
                tight = enlarged(x-3,y-8,last+6-(x-3),24).Where(coversInk).ToArray();
            }
            words.Texts.Remove(label);
            if (wide.Length == 1 && tight.Length == 1 && wide[0].Text == tight[0].Text &&
                (label.X+label.Width <= x+95 || label.Text.StartsWith(wide[0].Text,StringComparison.Ordinal)))
                words.Texts.Add(wide[0]);
        }
    }

    private static void AnalyzeActualParty(Bitmap image, BjxLoginFrame words, BjxTenSoloFrame result)
    {
        BjxLoginText count = FindRaid(words, PartyTitle, 21, 321, 83, 370);
        if (count == null || Find(words, "1~3", 95, 159, 186, 206) == null ||
            Find(words, "全部", 280, 159, 369, 207) == null) return;
        result.QuestTab = Point(words, "任务追踪", 49, 213);
        if (count.Text.Replace(" ", "") != "10/25") return;

        var names = new string[10];
        int live=0;
        for (int i = 0; i < names.Length; i++)
        {
            int x = 93 + 94 * (i % 2), y = 238 + 52 * (i / 2);
            BjxLoginText label = FindRaid(words, PartyName, x - 3, y - 7, x + 95, y + 18);
            Color health = image.GetPixel(x + (i % 2 == 0 ? 9 : 12), y + 16);
            if (health.R < 35 && health.G >= 115 && health.B - health.G >= 45) live++;
            if (label != null) names[i] = label.Text;
        }
        result.FullLivePartyVisible=live==10;
        if (result.FullLivePartyVisible && names.All(n=>n!=null)) result.ActiveParty=names;
    }
}
