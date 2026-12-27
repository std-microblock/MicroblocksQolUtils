using System.Collections;
using System.Reflection;
using System.Runtime.CompilerServices;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using Monocle;

namespace Celeste.Mod.MicroblocksQolUtils;

public sealed partial class MaterialModOptions {
    private static readonly ConditionalWeakTable<Type, FadeVisibleMember> fadeVisibleMembers = new();
    private static readonly ConditionalWeakTable<TextMenu.Item, DynamicDescriptionCache>
        dynamicDescriptionCaches = new();

    private sealed class FadeVisibleMember(MemberInfo? member) {
        public MemberInfo? Member { get; } = member;
    }

    private sealed class DynamicDescriptionCache {
        public Delegate? Change;
        public readonly HashSet<TextMenu.Item> Referenced = [];
    }

    private bool UpdateSearchInput(ModOptionsLayout layout) {
        Vector2 mouse = MaterialTouch.Position;
        if (MaterialTouch.PressedLeftButton) {
            if (layout.TabSearch.Contains(mouse)) {
                FocusSearch(SearchTarget.Tabs, layout.TabSearch, mouse);
                return true;
            }
            if (layout.SettingSearch.Contains(mouse)) {
                FocusSearch(SearchTarget.Settings, layout.SettingSearch, mouse);
                return true;
            }
        }
        if (MInput.Keyboard.Check(Keys.LeftControl, Keys.RightControl)
            && MInput.Keyboard.Pressed(Keys.F)) {
            SetSearchTarget(MInput.Keyboard.Check(Keys.LeftShift, Keys.RightShift)
                ? SearchTarget.Tabs
                : SearchTarget.Settings);
            return true;
        }
        if (searchTarget == SearchTarget.None) return false;
        if (Input.MenuCancel.Pressed || MaterialTextInputFocus.Pressed(Keys.Escape)) {
            SetSearchTarget(SearchTarget.None);
            return true;
        }
        if (MaterialTextInputFocus.Pressed(Keys.Enter)) {
            SetSearchTarget(SearchTarget.None);
            return true;
        }
        if (MaterialTouch.PressedLeftButton
            && !layout.TabSearch.Contains(mouse)
            && !layout.SettingSearch.Contains(mouse)) {
            SetSearchTarget(SearchTarget.None);
            return false;
        }
        TextEditBuffer buffer = SearchBuffer(searchTarget);
        if (TextEditShortcuts.Handle(buffer)) {
            imeText = "";
            SearchChanged();
            return true;
        }
        UpdateSearchCaret(buffer);
        return true;
    }

    /// <summary>Focuses a search box and places the caret at the click.</summary>
    private void FocusSearch(SearchTarget target, MaterialRect rect, Vector2 mouse) {
        SetSearchTarget(target);
        TextEditBuffer buffer = SearchBuffer(target);
        TextEditGeometry.TextWindow window = TextEditGeometry.Window(buffer, rect.Width - 74f,
            0.28f, UiFontWeight.Regular);
        buffer.SetCursor(TextEditGeometry.IndexFromX(buffer, mouse.X - (rect.X + 54f), window,
            0.28f, UiFontWeight.Regular), MaterialTextInputFocus.ShiftDown);
        searchBlink.Reset();
        Audio.Play("event:/ui/main/button_select");
    }

    private TextEditBuffer SearchBuffer(SearchTarget target) => target switch {
        SearchTarget.Tabs => tabSearch,
        SearchTarget.Settings => settingSearch,
        SearchTarget.Subpage when subpageStack.Count > 0 => subpageStack[^1].Search,
        _ => settingSearch
    };

    private void UpdateSearchCaret(TextEditBuffer buffer) {
        bool shift = MaterialTextInputFocus.ShiftDown;
        // Left/right repeat while held; Home/End/Delete are single-shot.
        bool left = searchLeftRepeat.Update(MaterialTextInputFocus.Down(Keys.Left),
            Engine.RawDeltaTime);
        bool right = searchRightRepeat.Update(MaterialTextInputFocus.Down(Keys.Right),
            Engine.RawDeltaTime);
        if (left) buffer.MoveLeft(shift);
        else if (right) buffer.MoveRight(shift);
        else if (MaterialTextInputFocus.Pressed(Keys.Home)) buffer.MoveHome(shift);
        else if (MaterialTextInputFocus.Pressed(Keys.End)) buffer.MoveEnd(shift);
        else if (MaterialTextInputFocus.Pressed(Keys.Delete)) buffer.Delete();
        else return;
        searchBlink.Reset();
    }

    private void SetSearchTarget(SearchTarget target) {
        if (searchTarget == target) return;
        bool wasFocused = searchTarget != SearchTarget.None;
        bool isFocused = target != SearchTarget.None;
        searchTarget = target;
        imeText = "";
        searchLeftRepeat.Reset();
        searchRightRepeat.Reset();
        if (wasFocused && !isFocused) {
            tabSearch.CollapseSelection();
            settingSearch.CollapseSelection();
            if (subpageStack.Count > 0) subpageStack[^1].Search.CollapseSelection();
        }
        if (!wasFocused && isFocused) {
            searchBlink.Reset();
            TextInput.OnInput += OnTextInput;
            TextInputEXT.TextEditing += OnTextEditing;
            MaterialTextInputFocus.Focus(this);
        } else if (wasFocused && !isFocused) {
            TextInput.OnInput -= OnTextInput;
            TextInputEXT.TextEditing -= OnTextEditing;
            MaterialTextInputFocus.Blur(this);
        }
    }

    private void OnTextInput(char character) {
        if (searchTarget == SearchTarget.None) return;
        TextEditBuffer buffer = SearchBuffer(searchTarget);
        bool changed = character == '\b'
            ? buffer.Backspace()
            : !char.IsControl(character) && buffer.Insert(character);
        if (!changed) return;
        imeText = "";
        searchBlink.Reset();
        SearchChanged();
    }

    private void OnTextEditing(string? text, int start, int length) {
        _ = start;
        _ = length;
        if (searchTarget == SearchTarget.None) return;
        imeText = text ?? "";
        searchBlink.Reset();
    }

    private void SearchChanged() {
        if (searchTarget == SearchTarget.Subpage) {
            CloseDropdown(playSound: false);
            if (subpageStack.Count > 0) {
                SubpageEntry entry = subpageStack[^1];
                entry.Scroll.Reset();
                NormalizeSubpageSelection(entry);
            }
            return;
        }
        CloseDropdown(playSound: false);
        if (searchTarget == SearchTarget.Tabs) {
            tabScroll.Reset();
            List<int> visible = FilteredTabIndices();
            if (visible.Count > 0 && !visible.Contains(selectedTab)) selectedTab = visible[0];
        } else {
            rowScroll.Reset();
        }
        ApplyTabVisibility();
        EnsureTabVisible(ModOptionsLayout.Create(0f));
        EnsureSelectionVisible(ModOptionsLayout.Create(0f));
    }

    private List<int> FilteredTabIndices() {
        List<int> result = [];
        string search = tabSearch.Text.Trim();
        for (int index = 0; index < tabs.Count; index++) {
            ModTab tab = tabs[index];
            if (search.Length == 0
                || tab.Title.Contains(search, StringComparison.CurrentCultureIgnoreCase)
                || tab.Version.Contains(search, StringComparison.CurrentCultureIgnoreCase)) {
                result.Add(index);
            }
        }
        return result;
    }

    private bool MatchesSettingSearch(ModTab tab, TextMenu.Item item) =>
        MatchesItemSearch(item, tab.Items, settingSearch.Text.Trim());

    private static bool SubpageItemMatches(SubpageEntry entry, TextMenu.Item item) =>
        MatchesItemSearch(item, ContainerItems(entry.Container), entry.Search.Text.Trim());

    private static bool MatchesItemSearch(TextMenu.Item item,
        IReadOnlyList<TextMenu.Item> descriptionItems, string search) {
        if (search.Length == 0) return true;
        if (TryGetSearchLabel(item, out string label)
            && label.Contains(search, StringComparison.CurrentCultureIgnoreCase)) return true;
        if (TryGetOption(item, out OptionSnapshot option) && option.Options.Count > 0
            && option.Options[Math.Clamp(option.Index, 0, option.Options.Count - 1)]
                .Contains(search, StringComparison.CurrentCultureIgnoreCase)) return true;
        foreach (TextMenuExt.SubHeaderExt description in
            DescriptionCandidates(descriptionItems, item)) {
            if (description.Title.Contains(search, StringComparison.CurrentCultureIgnoreCase))
                return true;
        }
        return false;
    }

    private static bool IsLayoutSpacer(TextMenu.Item item) =>
        !item.Selectable
        && item is not TextMenu.SubHeader
        && !IsDescriptionItem(item)
        && !TryGetLabel(item, out _)
        && item.Height() < ActiveFont.LineHeight * 0.5f;

    private static bool IsDescriptionItem(TextMenu.Item item) =>
        TryGetDescriptionItem(item, out _);

    private static bool TryGetDescriptionItem(TextMenu.Item item,
        [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out TextMenuExt.SubHeaderExt? description) {
        if (item is TextMenuExt.EaseInSubHeaderExt easeIn) {
            description = easeIn;
            return true;
        }
        if (item is not TextMenuExt.SubHeaderExt subHeaderExt) {
            description = null;
            return false;
        }
        Type type = item.GetType();
        if (!fadeVisibleMembers.TryGetValue(type, out FadeVisibleMember? entry)) {
            MemberInfo? member = (MemberInfo?)type.GetProperty("FadeVisible",
                    BindingFlags.Instance | BindingFlags.Public)
                ?? type.GetField("FadeVisible", BindingFlags.Instance | BindingFlags.Public);
            if (member is PropertyInfo property && property.PropertyType != typeof(bool)) member = null;
            else if (member is FieldInfo field && field.FieldType != typeof(bool)) member = null;
            entry = new FadeVisibleMember(member);
            fadeVisibleMembers.Add(type, entry);
        }
        description = entry.Member is null ? null : subHeaderExt;
        return entry.Member is not null;
    }

    private static bool DescriptionFadeVisible(TextMenuExt.SubHeaderExt description) {
        if (description is TextMenuExt.EaseInSubHeaderExt easeIn) return easeIn.FadeVisible;
        Type type = description.GetType();
        if (!fadeVisibleMembers.TryGetValue(type, out FadeVisibleMember? entry)
            || entry.Member is not { } member) return true;
        try {
            object? value = member is PropertyInfo property
                ? property.GetValue(description)
                : ((FieldInfo)member).GetValue(description);
            return value is true;
        } catch {
            return false;
        }
    }

    private static bool TryGetSearchLabel(TextMenu.Item item, out string label) {
        if (item is TextMenu.SubHeader header) {
            label = header.Title;
            return label.Length > 0;
        }
        return TryGetLabel(item, out label);
    }

    private List<RowEntry> VisibleRows() {
        if (tabs.Count == 0 || !FilteredTabIndices().Contains(selectedTab)) return [];
        ModTab tab = tabs[selectedTab];
        return ContainerRows(tab.Items, item => SourceTabFor(item, tab).Items);
    }

    private static List<RowEntry> ContainerRows(IReadOnlyList<TextMenu.Item> items,
        Func<TextMenu.Item, IReadOnlyList<TextMenu.Item>> descriptionItems) {
        List<RowEntry> rows = [];
        bool hasOwner = false;
        foreach (TextMenu.Item item in items) {
            if (TryGetDescriptionItem(item, out TextMenuExt.SubHeaderExt? description)) {
                if (!hasOwner && !string.IsNullOrWhiteSpace(description.Title)
                    && description.Alpha > 0.01f)
                    rows.Add(new RowEntry(description, null));
                continue;
            }
            hasOwner = true;
            if (!item.Visible) continue;
            if (IsLayoutSpacer(item)) continue;
            rows.Add(new RowEntry(item, SelectDescription(descriptionItems(item), item)));
        }
        return rows;
    }

    private static List<TextMenuExt.SubHeaderExt> DescriptionCandidates(
        IReadOnlyList<TextMenu.Item> items, TextMenu.Item owner) {
        List<TextMenuExt.SubHeaderExt> result = [];
        int index = IndexOf(items, owner);
        for (int next = index + 1; next < items.Count; next++) {
            if (!TryGetDescriptionItem(items[next], out TextMenuExt.SubHeaderExt? description)) break;
            if (!string.IsNullOrWhiteSpace(description.Title)) result.Add(description);
        }
        return result;
    }

    private static int IndexOf(IReadOnlyList<TextMenu.Item> items, TextMenu.Item owner) {
        for (int index = 0; index < items.Count; index++) {
            if (ReferenceEquals(items[index], owner)) return index;
        }
        return -1;
    }

    private static TextMenuExt.SubHeaderExt? SelectDescription(
        IReadOnlyList<TextMenu.Item> items, TextMenu.Item owner) {
        List<TextMenuExt.SubHeaderExt> candidates = DescriptionCandidates(items, owner);
        if (candidates.Count == 0) return null;
        string relaunch = Dialog.Clean("MODOPTIONS_NEEDSRELAUNCH");
        TextMenuExt.SubHeaderExt? warning = candidates.LastOrDefault(description =>
            DescriptionFadeVisible(description)
            && !string.Equals(description.Title, relaunch, StringComparison.CurrentCultureIgnoreCase)
            && IsWarningColor(description.TextColor));
        if (warning is not null) return warning;
        TextMenuExt.SubHeaderExt? regularVisible = candidates.FirstOrDefault(description =>
            DescriptionFadeVisible(description) && description.TextColor == Color.Gray);
        if (regularVisible is not null) return regularVisible;
        TextMenuExt.SubHeaderExt? active = candidates.FirstOrDefault(description =>
            DescriptionFadeVisible(description)
            && !string.Equals(description.Title, relaunch, StringComparison.CurrentCultureIgnoreCase));
        if (active is not null) return active;
        HashSet<TextMenu.Item> dynamicDescriptions = DynamicDescriptions(owner, candidates);
        TextMenuExt.SubHeaderExt? regular = candidates.FirstOrDefault(description =>
            description.TextColor == Color.Gray
            && !dynamicDescriptions.Contains(description));
        if (regular is not null) return regular;
        TextMenuExt.SubHeaderExt? custom = candidates.FirstOrDefault(description =>
            description is not TextMenuExt.EaseInSubHeaderExt
            && !dynamicDescriptions.Contains(description));
        if (custom is not null) return custom;
        return candidates.FirstOrDefault(description =>
            string.Equals(description.Title, relaunch, StringComparison.CurrentCultureIgnoreCase));
    }

    private static HashSet<TextMenu.Item> DynamicDescriptions(TextMenu.Item owner,
        List<TextMenuExt.SubHeaderExt> candidates) {
        Delegate? change = TryGetOption(owner, out OptionSnapshot snapshot)
            ? snapshot.ChangeField?.GetValue(owner) as Delegate
            : null;
        DynamicDescriptionCache cache = dynamicDescriptionCaches.GetValue(owner,
            _ => new DynamicDescriptionCache());
        if (ReferenceEquals(cache.Change, change)) return cache.Referenced;
        cache.Change = change;
        cache.Referenced.Clear();
        if (change is not null)
            CollectDescriptionReferences(change, new HashSet<TextMenu.Item>(candidates),
                cache.Referenced);
        return cache.Referenced;
    }

    private static void CollectDescriptionReferences(Delegate change,
        HashSet<TextMenu.Item> candidates, HashSet<TextMenu.Item> result) {
        foreach (Delegate handler in change.GetInvocationList()) {
            if (handler.Target is { } target)
                ScanDescriptionReferences(target, candidates, result, depth: 0);
        }
    }

    private static void ScanDescriptionReferences(object? value,
        HashSet<TextMenu.Item> candidates, HashSet<TextMenu.Item> result, int depth) {
        if (value is null || depth > 2) return;
        if (value is TextMenu.Item item) {
            if (candidates.Contains(item)) result.Add(item);
            return;
        }
        if (value is string || value is Type || value is MemberInfo || value is Delegate) return;
        if (value is IDictionary dictionary) {
            if (depth >= 2) return;
            try {
                foreach (DictionaryEntry entry in dictionary) {
                    ScanDescriptionReferences(entry.Key, candidates, result, depth + 1);
                    ScanDescriptionReferences(entry.Value, candidates, result, depth + 1);
                }
            } catch {
            }
            return;
        }
        if (value is IEnumerable enumerable) {
            if (depth >= 2) return;
            try {
                foreach (object? entry in enumerable)
                    ScanDescriptionReferences(entry, candidates, result, depth + 1);
            } catch {
            }
            return;
        }
        Type type = value.GetType();
        if (type.IsPrimitive || type.IsEnum) return;
        if (depth > 0 && !type.IsValueType) return;
        foreach (FieldInfo field in type.GetFields(
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)) {
            if (field.FieldType.IsPrimitive || field.FieldType.IsEnum) continue;
            try {
                ScanDescriptionReferences(field.GetValue(value), candidates, result, depth + 1);
            } catch {
            }
        }
    }

    private static bool IsWarningColor(Color color) =>
        color == Color.OrangeRed || color == Color.Goldenrod || color == Color.Red || color == Color.Yellow;

    private void TouchSearch(SearchTarget target, string value) {
        SetSearchTarget(target);
        if (target == SearchTarget.Tabs) tabSearch.SetText(value);
        else if (target == SearchTarget.Subpage) {
            if (subpageStack.Count > 0) subpageStack[^1].Search.SetText(value);
        } else settingSearch.SetText(value);
        SearchChanged();
        SetSearchTarget(SearchTarget.None);
    }
}
