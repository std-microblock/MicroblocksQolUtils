using System.Runtime.CompilerServices;
using Microsoft.Xna.Framework;

namespace Celeste.Mod.MicroblocksQolUtils;

public sealed partial class MaterialModOptions {

    private readonly record struct DescriptionLineKey(
        string Text,
        float RowWidth,
        bool Embedded,
        bool ListRow
    );

    private static readonly Dictionary<DescriptionLineKey, List<string>> descriptionLineCache = [];

    private static void ClearDescriptionLineCache() => descriptionLineCache.Clear();

    private static MaterialRect TextControlRect(MaterialRect rect) => new(
        rect.Right - 504f,
        rect.Center.Y - 24f,
        480f,
        48f
    );
    private ModOptionsLayout SubpageContentLayout(ModOptionsLayout layout,
        out TextMenuExt.SubHeaderExt? description, out List<string>? descriptionLines,
        out float descriptionHeight) {
        description = SubpageEntryDescription(subpageStack.Count - 1);
        descriptionLines = null;
        descriptionHeight = 0f;
        if (description is null) return layout;
        descriptionLines = DescriptionLines(description.Title, layout.Rows.Width, embedded: false,
            listRow: true);
        descriptionHeight = DescriptionHeight(descriptionLines);
        MaterialRect rows = new(
            layout.Rows.X,
            layout.Rows.Y + descriptionHeight + RowGap,
            layout.Rows.Width,
            Math.Max(0f, layout.Rows.Height - descriptionHeight - RowGap)
        );
        return layout with { Rows = rows };
    }

    private static MaterialRect SubpageDescriptionRect(ModOptionsLayout layout, float height) => new(
        layout.Rows.X,
        layout.Rows.Y,
        layout.Rows.Width,
        height
    );

    private List<RowPlacement> RowPlacements(ModOptionsLayout layout) {
        List<RowPlacement> placements = [];
        float y = layout.Rows.Y - ActiveRowScroll.Offset;
        foreach (RowEntry row in ActiveRows()) {
            float height = RowHeight(row, layout.Rows.Width);
            placements.Add(new RowPlacement(row.Item, row.Description,
                new MaterialRect(layout.Rows.X, y, layout.Rows.Width, height)));
            y += height + RowGap;
        }
        return placements;
    }

    private float MaxRowScroll(ModOptionsLayout layout) {
        float height = 0f;
        int count = 0;
        foreach (RowEntry row in ActiveRows()) {
            height += RowHeight(row, layout.Rows.Width);
            count++;
        }
        height += Math.Max(0, count - 1) * RowGap;
        return Math.Max(0f, height - layout.Rows.Height);
    }

    private float MaxTabScroll(ModOptionsLayout layout) {
        int count = FilteredTabIndices().Count;
        return Math.Max(0f, count * (TabHeight + TabGap) - TabGap - layout.NavigationItems.Height);
    }

    private int TabIndexAt(Vector2 point, ModOptionsLayout layout) {
        if (!layout.NavigationItems.Contains(point)) return -1;
        List<int> visible = FilteredTabIndices();
        for (int position = 0; position < visible.Count; position++) {
            if (layout.Tab(position, tabScroll.Offset).Contains(point)) return visible[position];
        }
        return -1;
    }

    private RowPlacement? RowAt(Vector2 point, ModOptionsLayout layout) {
        if (!layout.Rows.Contains(point)) return null;
        foreach (RowPlacement placement in RowPlacements(layout)) {
            if (placement.Rect.Contains(point)) return placement;
        }
        return null;
    }

    private MaterialRect DropdownRect(ModOptionsLayout layout, TextMenu.Item item, int optionCount) {
        RowPlacement? placement = RowPlacements(layout).FirstOrDefault(row => row.Item == item);
        MaterialRect control = placement is { Item: not null } row
            ? OptionControlRect(row.Rect)
            : OptionControlRect(new MaterialRect(layout.Rows.X, layout.Rows.Y, layout.Rows.Width, 78f));
        float height = DropdownVisibleCount(optionCount) * DropdownItemHeight + 12f;
        float y = control.Bottom + 6f;
        if (y + height > layout.Content.Bottom - 12f) y = control.Y - height - 6f;
        y = Math.Clamp(y, layout.Content.Y + 10f, Math.Max(layout.Content.Y + 10f,
            layout.Content.Bottom - height - 10f));
        return new MaterialRect(control.X, y, control.Width, height);
    }

    private static MaterialRect DropdownItemRect(MaterialRect dropdown, int visibleIndex) => new(
        dropdown.X + 6f,
        dropdown.Y + 6f + visibleIndex * DropdownItemHeight,
        dropdown.Width - 12f,
        DropdownItemHeight
    );

    private static int DropdownVisibleCount(int optionCount) =>
        Math.Min(DropdownMaxVisibleItems, optionCount);

    private static MaterialRect SwitchControlArea(MaterialRect rect) => new(
        rect.Right - 360f,
        rect.Y,
        336f,
        rect.Height
    );

    private static MaterialRect SwitchRect(MaterialRect rect) => new(
        rect.Right - 86f,
        rect.Center.Y - 16f,
        62f,
        32f
    );

    private static MaterialRect OptionControlRect(MaterialRect rect) => new(
        rect.Right - 424f,
        rect.Center.Y - 24f,
        400f,
        48f
    );

    private static MaterialRect SliderControlRect(MaterialRect rect) {
        MaterialRect control = OptionControlRect(rect);
        return new MaterialRect(control.X + 10f, control.Center.Y + 8f, control.Width - 20f, 8f);
    }

    private static MaterialRect ActionControlRect(MaterialRect rect) => new(
        rect.Right - 304f,
        rect.Center.Y - 22f,
        280f,
        44f
    );

    private static MaterialRect TabPinRect(MaterialRect rect) => new(
        rect.Right - 44f,
        rect.Center.Y - 20f,
        40f,
        40f
    );

    private static MaterialRect FavoriteRect(MaterialRect rect) => new(
        rect.X + 8f,
        rect.Center.Y - 20f,
        40f,
        40f
    );

    private static MaterialRect PrimaryRect(RowPlacement placement) => new(
        placement.Rect.X,
        placement.Rect.Y,
        placement.Rect.Width,
        placement.Rect.Height
    );

    private static float RowHeight(RowEntry row, float rowWidth) {
        if (row.Description is null
            && TryGetDescriptionItem(row.Item, out TextMenuExt.SubHeaderExt? standalone))
            return DescriptionHeight(standalone.Title, rowWidth, embedded: false, listRow: true);
        float height = PrimaryRowHeight(row.Item);
        if (row.Description is { } description) {
            height = Math.Max(height,
                DescribedTitleHeight + DescriptionHeight(description.Title, rowWidth, embedded: true));
        }
        return height;
    }

    private static float PrimaryRowHeight(TextMenu.Item item) {
        if (item is TextMenu.SubHeader) return 54f;
        return StandardRowHeight;
    }

    private static float DescriptionHeight(string text, float rowWidth, bool embedded, bool listRow = false) =>
        DescriptionHeight(DescriptionLines(text, rowWidth, embedded, listRow));

    private static float DescriptionHeight(List<string> lines) =>
        DescriptionTopPadding
        + Math.Max(1, lines.Count) * DescriptionLineHeight
        + DescriptionBottomPadding;

    private static List<string> DescriptionLines(string text, float rowWidth, bool embedded,
        bool listRow = false) {
        DescriptionLineKey key = new(text, rowWidth, embedded, listRow);
        if (descriptionLineCache.TryGetValue(key, out List<string>? cached)) return cached;
        float width = embedded
            ? Math.Max(80f, rowWidth - RowTextOffset - 456f)
            : Math.Max(80f, rowWidth - (listRow ? 0f : 24f) - 62f);
        List<string> lines = MaterialTextUtil.WrapLines(text, width, DescriptionScale, 4);
        descriptionLineCache[key] = lines;
        return lines;
    }

    private static string ItemKey(TextMenu.Item item) =>
        $"mod-options.item.{RuntimeHelpers.GetHashCode(item)}";
}
