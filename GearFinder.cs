using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using GamesByMalcs.Melvor2;
using GamesByMalcs.Melvor2.Components.Equipment;
using GamesByMalcs.Melvor2.Components.ItemEquipping;
using GamesByMalcs.Melvor2.Components.Toolbelt;
using GamesByMalcs.Melvor2.Components.ToolbeltEquipping;
using GamesByMalcs.Melvor2.Conditions;
using GamesByMalcs.Melvor2.CustomControls;
using GamesByMalcs.Melvor2.Data.Items;
using GamesByMalcs.Melvor2.Entities;
using GamesByMalcs.Melvor2.Entities.Bank;
using GamesByMalcs.Melvor2.Tooltips;
using GamesByMalcs.Melvor2.UIServices;
using Godot;
using MelvorModLoader;

namespace GearFinder;

/// <summary>
/// The game's equipment and toolbelt pickers list only items in the bank. This adds a "Not owned yet" section under
/// the list with every other item that fits the slot, drawn like the game's own rows but grayed. Clicking one opens
/// where it comes from, with a Buy button for shop purchases and a Go button for skills and combat.
/// It only adds its own nodes; the game's list, filters and equip buttons are untouched.
/// </summary>
public class GearFinderMod : IMod
{
    const string SectionName = "GearFinderSection";

    ModContext _ctx = null!;
    readonly List<Control> _menus = new();                       // picker windows seen in the scene
    readonly Dictionary<Control, string> _shownFor = new();      // menu -> slot type id it was last filled for
    readonly HashSet<Type> _loggedLayout = new();                // picker kinds whose layout was written to the log

    public void OnLoad(ModContext ctx)
    {
        _ctx = ctx;
        ctx.Tree.NodeAdded += node =>
        {
            if (node is EquipmentContextMenu or ToolbeltContextMenu) _menus.Add((Control)node);
        };
        ctx.Frame += Tick;
        ctx.Log("Ready. Open an equipment or toolbelt slot to see the items you do not own yet.");
    }

    void Tick()
    {
        if (GameAccess.IsComputingOffline) return;
        Game? game = GameAccess.CurrentGame;
        if (game is not { IsSaveLoaded: true }) return;

        for (int i = _menus.Count - 1; i >= 0; i--)
        {
            Control menu = _menus[i];
            if (!GodotObject.IsInstanceValid(menu)) { _menus.RemoveAt(i); _shownFor.Remove(menu); continue; }
            if (!menu.IsVisibleInTree()) { _shownFor.Remove(menu); continue; }   // refill next time it opens

            (string? key, Func<Item, bool>? fits, Func<Item, ConditionGroup?>? requirements) = SlotOf(menu);
            if (key == null || fits == null || requirements == null) continue;
            if (_shownFor.TryGetValue(menu, out string? shown) && shown == key) continue;

            try
            {
                Fill(game, menu, fits, requirements);
                _shownFor[menu] = key;
            }
            catch (Exception ex)
            {
                _shownFor[menu] = key;   // do not retry every frame
                _ctx.Log("Could not add the unowned items: " + ex);
            }
        }
    }

    // Which slot a picker shows, how to test whether an item fits it, and where the item's requirements are.
    static (string?, Func<Item, bool>?, Func<Item, ConditionGroup?>?) SlotOf(Control menu)
    {
        switch (menu)
        {
            case EquipmentContextMenu { Slot: { } slot }:
            {
                EquipmentType type = slot.Slot.FitsType;
                return ("equipment:" + type.Id,
                    item => item.Capabilities.TryGet<EquipmentCapability>(out var cap) && cap.Type == type,
                    item => item.Capabilities.TryGet<EquipmentCapability>(out var cap) ? cap.Requirements : null);
            }
            case ToolbeltContextMenu { Slot: { } slot }:
            {
                var type = slot.Slot.FitsType;
                return ("toolbelt:" + type.Id,
                    item => item.Capabilities.TryGet<ToolbeltCapability>(out var cap) && cap.FitsInSlot == type,
                    item => item.Capabilities.TryGet<ToolbeltCapability>(out var cap) ? cap.Requirements : null);
            }
            default:
                return (null, null, null);
        }
    }

    void Fill(Game game, Control menu, Func<Item, bool> fits, Func<Item, ConditionGroup?> requirements)
    {
        // The game's item list. Its direct parent can be a container that stacks children on top of each other, so
        // climb to the nearest vertical box (the window's column: title, search, list, Unequip) and put the section
        // right after the list's branch of it. Then it sits between the list and the Unequip button.
        Control? list = menu.Get("RowContainer").As<Control>();
        if (list == null) return;
        Node anchor = list;
        while (anchor.GetParent() is { } up && up is not VBoxContainer && up != menu) anchor = up;
        if (anchor.GetParent() is not VBoxContainer parent)
        {
            _ctx.Log($"No column container above the list in {menu.GetType().Name}; nothing added.");
            return;   // layout not as expected: add nothing rather than overlap the game's list
        }
        parent.GetNodeOrNull(SectionName)?.Free();

        // Everything with a bank stack (placeholders included) is already in the game's list.
        var inBank = new HashSet<Item>();
        if (game.Entities.TryGetObjectById("MelvorBase:Bank", out GameEntity? e) && e is BankEntity bank)
            foreach (var stack in bank.Inventory.Stacks) inBank.Add(stack.Item);

        List<Item> missing = game.Data.GetDataRegistryOutput<Item>().GetAllObjects()
            .Where(item => fits(item) && !inBank.Contains(item))
            .OrderBy(item => item.DisplayName.Singular, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
        if (missing.Count == 0) return;

        // One of the game's own rows, to borrow its look: row style, height, icon size and name font.
        Control? sample = list.GetChildren().OfType<Control>().FirstOrDefault(c => c.Get("ItemName").VariantType != Variant.Type.Nil);
        Label? sampleName = sample?.Get("ItemName").As<Label>();
        TextureRect? sampleIcon = sample?.Get("ItemIcon").As<TextureRect>();
        if (!_loggedLayout.Contains(menu.GetType()))
        {
            _loggedLayout.Add(menu.GetType());
            _ctx.Log($"{menu.GetType().Name}: section goes after {anchor.Name} in {parent.Name}; " +
                     (sample == null ? "no owned row to copy the look from." : $"row look copied from {sample.GetType().Name} ({sample.Size.X:0}x{sample.Size.Y:0}, icon {sampleIcon?.Size.X:0})."));
        }

        ItemIndex index = Index(game);

        var section = new VBoxContainer { Name = SectionName, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        section.AddThemeConstantOverride("separation", 2);

        // The header folds the section to one line; the choice holds until the game closes.
        var header = new Button
        {
            Flat = true,
            Alignment = HorizontalAlignment.Left,
            FocusMode = Control.FocusModeEnum.None,
            TooltipText = "Show or hide the items you do not own",
        };
        header.AddThemeColorOverride("font_color", Gold);
        header.AddThemeColorOverride("font_hover_color", Gold.Lightened(0.25f));
        header.AddThemeFontSizeOverride("font_size", 13);
        section.AddChild(header);

        // Same number of columns as the game's own list, compact cards, at most two rows tall; past that it scrolls.
        // The game's list flows its cards by width, so count how many of its cards fit across it.
        int columns = list is GridContainer g && g.Columns > 0 ? g.Columns
            : sample is { Size.X: > 50 } && list.Size.X > 50 ? Math.Max(1, (int)((list.Size.X + 8) / (sample.Size.X + 8)))
            : 3;
        var grid = new GridContainer { Columns = columns, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        grid.AddThemeConstantOverride("h_separation", 4);
        grid.AddThemeConstantOverride("v_separation", 4);
        var gridScroll = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        gridScroll.AddChild(grid);
        section.AddChild(gridScroll);
        int gridRows = (missing.Count + columns - 1) / columns;
        void FitGrid()
        {
            float all = grid.GetCombinedMinimumSize().Y;
            float row = gridRows > 0 ? (all - 4 * (gridRows - 1)) / gridRows : all;
            gridScroll.CustomMinimumSize = new Vector2(0, Math.Min(all, row * 2 + 4));
        }
        grid.MinimumSizeChanged += FitGrid;

        // Where the selected item comes from, under the grid; takes no room until an item is clicked.
        var detail = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        detail.AddThemeConstantOverride("separation", 2);
        var detailScroll = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, Visible = false };
        detailScroll.AddChild(detail);
        section.AddChild(detailScroll);
        detail.MinimumSizeChanged += () => detailScroll.CustomMinimumSize = new Vector2(0, Math.Min(200, detail.GetCombinedMinimumSize().Y));

        void ShowFolded()
        {
            header.Text = $"NOT OWNED ({missing.Count})  {(_collapsed ? "\u25B8" : "\u25BE")}";
            gridScroll.Visible = !_collapsed;
            if (_collapsed) detailScroll.Visible = false;
        }
        header.Pressed += () => { _collapsed = !_collapsed; ShowFolded(); };
        ShowFolded();

        float iconSize = 32;
        Item? selected = null;
        Label? selectedName = null;
        foreach (Item item in missing)
        {
            List<SourceLine> lines;
            try { lines = Sources.For(game, index, item); }
            catch (Exception ex) { _ctx.Log($"Reading the sources of {item.Id} failed: {ex}"); lines = new(); }
            ConditionGroup? needs = requirements(item);

            (Control card, Action<Action> onPress) = MakeCard(sample);
            AttachItemTooltip(menu, card, item);

            var content = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
            content.AddThemeConstantOverride("separation", 6);
            content.AddChild(new TextureRect
            {
                Texture = item.Icon,
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
                CustomMinimumSize = new Vector2(iconSize, iconSize),
                SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
                Modulate = new Color(0.6f, 0.6f, 0.6f, 0.6f),   // grayed: not yours yet
                MouseFilter = Control.MouseFilterEnum.Ignore,
            });
            var text = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, Alignment = BoxContainer.AlignmentMode.Center, MouseFilter = Control.MouseFilterEnum.Ignore };
            text.AddThemeConstantOverride("separation", -2);
            var name = new Label
            {
                Text = item.DisplayName.Singular,
                TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
                MouseFilter = Control.MouseFilterEnum.Ignore,
            };
            // The game's card font (bold), a size smaller to fit the compact card.
            if (sampleName != null)
            {
                name.ThemeTypeVariation = sampleName.ThemeTypeVariation;
                if (sampleName.LabelSettings?.Duplicate() is LabelSettings settings)
                {
                    settings.FontSize = Math.Min(settings.FontSize, 16);
                    name.LabelSettings = settings;
                }
                else name.AddThemeFontSizeOverride("font_size", 16);
            }
            else name.AddThemeFontSizeOverride("font_size", 16);
            Color nameColor = needs is { AreMet: false } ? Faded : Dim;
            Tint(name, nameColor);
            text.AddChild(name);
            var summary = new Label
            {
                Text = Summary(lines),
                TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
                MouseFilter = Control.MouseFilterEnum.Ignore,
            };
            summary.AddThemeColorOverride("font_color", lines.Any(l => l.Act != null && !l.Locked) ? Gold : Faded);
            summary.AddThemeFontSizeOverride("font_size", 12);
            text.AddChild(summary);
            content.AddChild(text);
            card.AddChild(content);
            grid.AddChild(card);

            onPress(() =>
            {
                if (selectedName != null && GodotObject.IsInstanceValid(selectedName)) Tint(selectedName, (Color)selectedName.GetMeta("color"));
                foreach (Node old in detail.GetChildren()) old.QueueFree();
                if (ReferenceEquals(selected, item)) { selected = null; selectedName = null; detailScroll.Visible = false; return; }
                selected = item;
                selectedName = name;
                name.SetMeta("color", nameColor);
                Tint(name, Gold);
                detailScroll.Visible = true;
                BuildPanel(game, index, item, needs, detail, () => menu.SetDeferred(CanvasItem.PropertyName.Visible, false), () =>
                {
                    card.QueueFree();
                    foreach (Node old in detail.GetChildren()) old.QueueFree();
                    detailScroll.Visible = false;
                    selected = null;
                    selectedName = null;
                });
            });
        }
        parent.AddChild(section);
        parent.MoveChild(section, anchor.GetIndex() + 1);
    }

    // The game's own clickable row container, so hover and press look like the owned rows; a plain button if it
    // cannot be made.
    (Control, Action<Action>) MakeCard(Control? sample)
    {
        try
        {
            var card = new PanelButtonContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, FocusMode = Control.FocusModeEnum.None };
            if (sample != null)
            {
                card.ThemeTypeVariation = sample.ThemeTypeVariation;
                foreach (string style in new[] { "normal", "hover", "pressed", "hover_pressed", "disabled", "focus" })
                    if (sample.HasThemeStyleboxOverride(style)) card.AddThemeStyleboxOverride(style, sample.GetThemeStylebox(style));
            }
            // The game's card style pads deeply for its big rows; these are compact, so trim the padding (on copies).
            card.Ready += () =>
            {
                foreach (string style in new[] { "normal", "hover", "pressed", "hover_pressed", "disabled" })
                {
                    StyleBox box = card.GetThemeStylebox(style);
                    if (box == null && card.HasThemeStylebox(style, "Button")) box = card.GetThemeStylebox(style, "Button");
                    if (box?.Duplicate() is not StyleBox small) continue;
                    small.ContentMarginTop = Math.Min(small.ContentMarginTop < 0 ? 6 : small.ContentMarginTop, 6);
                    small.ContentMarginBottom = Math.Min(small.ContentMarginBottom < 0 ? 8 : small.ContentMarginBottom, 8);
                    small.ContentMarginLeft = Math.Min(small.ContentMarginLeft < 0 ? 6 : small.ContentMarginLeft, 6);
                    small.ContentMarginRight = Math.Min(small.ContentMarginRight < 0 ? 6 : small.ContentMarginRight, 6);
                    card.AddThemeStyleboxOverride(style, small);
                }
            };
            return (card, act => card.Pressed += act);
        }
        catch (Exception ex)
        {
            _ctx.Log("Using plain buttons for the rows: " + ex.Message);
            var button = new Button { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, FocusMode = Control.FocusModeEnum.None };
            return (button, act => button.Pressed += act);
        }
    }

    // What the card says under the name: the best way to get it.
    static string Summary(List<SourceLine> lines)
    {
        if (lines.Count == 0) return "no known source";
        SourceLine best = lines[0];
        string text = best.Verb == "Buy" ? "Shop" : best.Kind;
        if (best.Chance < 0.9995) text += " " + Percent(best.Chance);
        if (lines.Count > 1) text += $"  +{lines.Count - 1}";
        return text;
    }

    void BuildPanel(Game game, ItemIndex index, Item item, ConditionGroup? needs, VBoxContainer panel, Action closeMenu, Action bought)
    {
        // One square, framed box: what it takes to equip, then one aligned row per source.
        var frame = new PanelContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        frame.AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            BgColor = new Color(0.08f, 0.075f, 0.07f, 0.92f),
            BorderColor = new Color(0.36f, 0.33f, 0.27f),
            BorderWidthLeft = 1, BorderWidthTop = 1, BorderWidthRight = 1, BorderWidthBottom = 1,
            ContentMarginLeft = 8, ContentMarginRight = 6, ContentMarginTop = 4, ContentMarginBottom = 4,
        });
        var box = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        box.AddThemeConstantOverride("separation", 3);
        frame.AddChild(box);
        panel.AddChild(frame);

        if (needs is { Conditions.Count: > 0 })
            box.AddChild(Rich(Sources.Dim("To equip: ") + string.Join(Sources.Dim(", "),
                needs.Conditions.Select(c => c.IsMet ? Sources.Escape(Sources.StripTags(c.GetDescription(false, false))) : Sources.Red(Sources.StripTags(c.GetDescription(false, false))))), 13));

        List<SourceLine> lines = Sources.For(game, index, item);
        if (lines.Count == 0)
            box.AddChild(Rich(Sources.Dim("Nothing in the game's data gives this (an event, a quest or not obtainable yet)."), 13));

        var status = Rich("", 13);
        status.Visible = false;
        bool first = true;
        foreach (SourceLine line in lines)
        {
            if (!first) box.AddChild(Rule());
            first = false;

            var row = new HBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            row.AddThemeConstantOverride("separation", 8);

            var kind = new Label
            {
                Text = line.Kind.ToUpperInvariant(),
                CustomMinimumSize = new Vector2(92, 0),
                SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
                TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
            };
            kind.AddThemeColorOverride("font_color", Gold);
            kind.AddThemeFontSizeOverride("font_size", 12);
            row.AddChild(kind);

            var what = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, Alignment = BoxContainer.AlignmentMode.Center };
            what.AddThemeConstantOverride("separation", 0);
            // A shop purchase is usually named after the item itself; then the cost says it all.
            bool sameName = string.Equals(line.Name, item.DisplayName.Singular, StringComparison.CurrentCultureIgnoreCase);
            if (!sameName)
            {
                var name = new Label { Text = line.Name, TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis };
                name.AddThemeFontSizeOverride("font_size", 15);
                what.AddChild(name);
            }
            if (line.Detail != null) what.AddChild(Rich(line.Detail, 13));
            row.AddChild(what);

            var chance = new Label
            {
                Text = line.Chance < 0.9995 ? PercentLong(line.Chance) : "",
                CustomMinimumSize = new Vector2(64, 0),
                HorizontalAlignment = HorizontalAlignment.Right,
                SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
            };
            chance.AddThemeColorOverride("font_color", Dim);
            chance.AddThemeFontSizeOverride("font_size", 13);
            row.AddChild(chance);

            // Every row keeps the button column, so the chances line up whether or not there is a button.
            var act = new Button
            {
                Text = line.Verb ?? "",
                CustomMinimumSize = new Vector2(60, 26),
                SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
                FocusMode = Control.FocusModeEnum.None,
                Disabled = line.Act == null || line.Locked,
                Modulate = line.Verb == null ? new Color(1, 1, 1, 0) : Colors.White,
                MouseFilter = line.Verb == null ? Control.MouseFilterEnum.Ignore : Control.MouseFilterEnum.Stop,
                TooltipText = line.Verb switch
                {
                    "Buy" => "Buy one from the shop now",
                    "Open" => "Open one from your bank now",
                    "Go" => "Stop what you are doing, start this and go to it",
                    _ => "",
                },
            };
            act.AddThemeFontSizeOverride("font_size", 14);
            act.Pressed += () =>
            {
                (bool ok, string message) result;
                try { result = line.Act!(); }
                catch (Exception ex) { _ctx.Log("Failed: " + ex); result = (false, "That did not work (see MelvorModLoader.log)."); }
                status.Text = result.ok ? "[color=#e6bf59]" + Sources.Escape(result.message) + "[/color]" : Sources.Red(result.message);
                status.Visible = true;
                if (result.ok && line.Verb == "Buy") panel.GetTree().CreateTimer(1.5).Timeout += bought;
                if (result.ok && line.Verb == "Go") closeMenu();   // the screen moved to the action; the picker would cover it
            };
            row.AddChild(act);
            box.AddChild(row);
        }
        box.AddChild(status);
    }

    static ColorRect Rule() => new() { Color = new Color(0.36f, 0.33f, 0.27f, 0.45f), CustomMinimumSize = new Vector2(0, 1), MouseFilter = Control.MouseFilterEnum.Ignore };

    static RichTextLabel Rich(string bbcode, int size)
    {
        var label = MakeRich(bbcode);
        label.AddThemeFontSizeOverride("normal_font_size", size);
        return label;
    }

    static RichTextLabel MakeRich(string bbcode) => new()
    {
        BbcodeEnabled = true,
        Text = bbcode,
        FitContent = true,
        ScrollActive = false,
        AutowrapMode = TextServer.AutowrapMode.WordSmart,
        SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
        SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
        MouseFilter = Control.MouseFilterEnum.Ignore,
    };

    // A label with its own LabelSettings ignores the theme color; set it where it is read.
    static void Tint(Label label, Color color)
    {
        if (label.LabelSettings != null) label.LabelSettings.FontColor = color;
        else label.AddThemeColorOverride("font_color", color);
    }

    static readonly Color Gold = new(0.9f, 0.75f, 0.35f);
    static readonly Color Dim = new(0.78f, 0.8f, 0.84f);
    static readonly Color Faded = new(0.55f, 0.57f, 0.62f);

    static bool _collapsed;   // the section folded to its header, for this game session

    ItemIndex? _index;
    Game? _indexGame;

    // The source index is read once per open character (under 0.1 s).
    ItemIndex Index(Game game)
    {
        if (_index == null || !ReferenceEquals(_indexGame, game))
        {
            var watch = System.Diagnostics.Stopwatch.StartNew();
            _index = ItemIndex.Build(game);
            _indexGame = game;
            _ctx.Log($"Read where {_index.Count:N0} items come from in {watch.ElapsedMilliseconds} ms.");
        }
        return _index;
    }

    static string Percent(double chance) => Sources.Chance(chance);

    // The detail line adds the "1 in N" form for rare drops, the way drop rates are usually quoted.
    static string PercentLong(double chance) =>
        chance < 0.01 ? $"{Percent(chance)} (1 in {Math.Round(1 / chance):N0})" : Percent(chance);

    // The game's own item tooltip (and anything other mods hang off it), placed like the picker's rows.
    static void AttachItemTooltip(Control menu, Control card, Item item)
    {
        ServiceLocatedItemTooltip? template = FindTooltip(menu);
        var tip = new ServiceLocatedItemTooltip { Item = item };
        if (template != null)
        {
            tip.Placement = template.Placement;
            tip.FallbackPlacement = template.FallbackPlacement;
            tip.OffsetX = template.OffsetX; tip.OffsetY = template.OffsetY;
            tip.PaddingX = template.PaddingX; tip.PaddingY = template.PaddingY;
            tip.DelayOnShow = template.DelayOnShow; tip.DelayOnHide = template.DelayOnHide;
        }
        else
        {
            tip.Placement = PopupPlacement.Left;
            tip.FallbackPlacement = PopupPlacement.Right;
        }
        card.AddChild(tip);
        tip.AddTarget(card);
    }

    static ServiceLocatedItemTooltip? FindTooltip(Node node)
    {
        foreach (Node child in node.GetChildren())
        {
            if (child is ServiceLocatedItemTooltip found) return found;
            if (FindTooltip(child) is { } deeper) return deeper;
        }
        return null;
    }
}
