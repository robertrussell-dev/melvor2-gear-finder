using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using GamesByMalcs.Melvor2;
using GamesByMalcs.Melvor2.Components.Actions;
using GamesByMalcs.Melvor2.Components.ArtisanAction;
using GamesByMalcs.Melvor2.Components.CombatAreas;
using GamesByMalcs.Melvor2.Components.CraftingAction;
using GamesByMalcs.Melvor2.Components.Shop;
using GamesByMalcs.Melvor2.Conditions;
using GamesByMalcs.Melvor2.Core.InventoryWalletTransactions;
using GamesByMalcs.Melvor2.Data.Currencies;
using GamesByMalcs.Melvor2.Data;
using GamesByMalcs.Melvor2.Data.Items;
using GamesByMalcs.Melvor2.Data.Recipes;
using GamesByMalcs.Melvor2.Entities;
using GamesByMalcs.Melvor2.Entities.Combat;
using GamesByMalcs.Melvor2.Entities.Cooking;
using GamesByMalcs.Melvor2.Entities.Firemaking;
using GamesByMalcs.Melvor2.Entities.Fishing;
using GamesByMalcs.Melvor2.Entities.Herblore;
using GamesByMalcs.Melvor2.Entities.Mining;
using GamesByMalcs.Melvor2.Entities.Bank;
using GamesByMalcs.Melvor2.Components.ItemOpening;
using GamesByMalcs.Melvor2.Entities.Shop;
using GamesByMalcs.Melvor2.Entities.Thieving;
using GamesByMalcs.Melvor2.Entities.Woodcutting;
using GamesByMalcs.Melvor2.GameMenus.Pages;
using MelvorModLoader;

namespace GearFinder;

/// <summary>One place an item comes from, ready to show: what it is, how likely, what it costs (BBCode, may be
/// null), and the button that gets it: Verb is "Buy" or "Go", Act does it and says how it went. Locked lines are
/// shown but their button is off.</summary>
sealed record SourceLine(string Kind, string Name, double Chance, string? Detail, string? Verb, Func<(bool Ok, string Message)>? Act, bool Locked = false);

/// <summary>
/// Turns the index's raw owners (a recipe, an enemy, a tree...) into readable lines, and starts the ones a skill or
/// combat can do. Starting follows Action Queue's approach (by falorfrozen): stop what runs, then the skill's own
/// select call, which keeps the game's requirement checks in charge.
/// </summary>
static class Sources
{
    /// <param name="depth">0 for the item itself; 1 while describing where a chest that holds it comes from
    /// (one level only, so chests inside chests do not loop).</param>
    public static List<SourceLine> For(Game game, ItemIndex index, Item item, int depth = 0)
    {
        var lines = new List<SourceLine>();
        if (index.For(item) is not { } entry) return lines;
        foreach (ItemRef source in entry.Sources)
            lines.Add(Describe(game, index, source, depth));
        // Things you can do now first, then things you can do later, then the most likely.
        return lines.OrderBy(l => l.Act == null).ThenBy(l => l.Locked).ThenByDescending(l => l.Chance).ToList();
    }

    static ShopComponent? ShopOf(Game game) =>
        game.Entities.TryGetObjectById("MelvorBase:Shop", out GameEntity? e) && e is ShopEntity shop ? shop.Shop : null;

    static SourceLine Describe(Game game, ItemIndex index, ItemRef source, int depth)
    {
        object owner = source.Owner;
        string name = NameOf(owner);

        ShopComponent? shop = ShopOf(game);

        if (owner is ShopPurchase purchase && shop != null)
            return ShopLine(shop, purchase, source.Chance);

        if (owner is Dungeon dungeon)
            return new SourceLine("Dungeon", dungeon.DisplayName.Text, source.Chance, Dim("completion reward"),
                "Go", DungeonStarter(game, dungeon) is { } run ? Report(run, dungeon.DisplayName.Text) : null);

        if (owner is Item chest && chest.Capabilities.TryGet<OpenableCapability>(out _))
            return ChestLine(game, index, chest, source.Chance, depth);

        string? cost = shop != null && IngredientsOf(owner) is { } ingredients ? CostText(ingredients, shop) : null;
        foreach (GameEntity entity in game.Entities.GetAllObjects())
            foreach (ActionComponent action in entity.Components.Values.OfType<ActionComponent>())
                if (StarterFor(game, action, owner) is { } go)
                    return new SourceLine(entity.DisplayName.Text, name, source.Chance, cost, "Go", Report(go, name));

        if (owner is Enemy enemy)
        {
            (string place, Func<string?>? go) = EnemyStarter(game, enemy);
            return new SourceLine("Combat", name, source.Chance, place == "" ? null : Dim(place), go == null ? null : "Go",
                go == null ? null : Report(go, "fighting " + name));
        }
        return new SourceLine(Pretty(owner.GetType().Name), name, source.Chance, cost, null, null);
    }

    static Func<(bool, string)> Report(Func<string?> go, string what) => () =>
    {
        string? problem = go();
        return problem == null ? (true, "Started " + what + ".") : (false, problem);
    };

    // ---------------------------------------------------------------- chests

    // A chest (or any item you open) that can hold it. With chests in the bank: Open one, through the bank's own
    // opening. Without: where the chest comes from, and Go to the best place you can start now.
    static SourceLine ChestLine(Game game, ItemIndex index, Item chest, double chance, int depth)
    {
        string name = chest.DisplayName.Singular;
        BankEntity? bank = game.Entities.TryGetObjectById("MelvorBase:Bank", out GameEntity? e) ? e as BankEntity : null;
        int have = bank?.Inventory.GetQuantity(chest) ?? 0;
        if (have > 0 && bank != null)
            return new SourceLine("Chest", name, chance, Dim($"you have {have:N0}"), "Open", () =>
            {
                ItemOpenedEventArgs opened = bank.ItemOpening.OpenItem(chest, 1);
                return opened.Count > 0
                    ? (true, $"Opened a {name}; {Math.Max(0, have - opened.Count):N0} left. Check your bank for what it gave.")
                    : (false, $"The {name} did not open (a requirement is missing).");
            });

        List<SourceLine> from = depth == 0 ? For(game, index, chest, depth + 1) : new();
        SourceLine? best = from.FirstOrDefault(l => l.Verb == "Go" && l.Act != null && !l.Locked);
        string where = from.Count == 0 ? "no known source"
            : "comes from " + string.Join(", ", from.Take(3).Select(l => $"{l.Name} ({l.Kind.ToLowerInvariant()}, {Chance(l.Chance)})")) + (from.Count > 3 ? $" and {from.Count - 3} more" : "");
        return new SourceLine("Chest", name, chance, Dim("you have none; " + where), best == null ? null : "Go", best?.Act, Locked: best == null);
    }

    public static string Chance(double chance) =>
        chance >= 0.9995 ? "always"
        : chance >= 0.1 ? $"{chance * 100:0.#}%"
        : chance >= 0.01 ? $"{chance * 100:0.##}%"
        : $"{(chance * 100).ToString("G2", System.Globalization.CultureInfo.CurrentCulture)}%";

    // ---------------------------------------------------------------- shop

    static SourceLine ShopLine(ShopComponent shop, ShopPurchase purchase, double chance)
    {
        string name = purchase.DisplayName.Text;
        if (string.IsNullOrWhiteSpace(name)) name = purchase.Id;
        const string where = "Shop";
        string cost = CostText(purchase.Costs, shop);
        if (shop.IsPurchased(purchase))
            return new SourceLine(where, name, chance, Dim("bought already (buy limit reached)"), null, null, Locked: true);
        if (!purchase.Requirements.AreMet)
        {
            string needs = string.Join(", ", purchase.Requirements.Conditions.Where(c => !c.IsMet).Select(c => StripTags(c.GetDescription(false, false))));
            return new SourceLine(where, name, chance, cost + "\n" + Red("Needs " + needs), "Buy", null, Locked: true);
        }
        return new SourceLine(where, name, chance, cost, "Buy", () =>
        {
            InventoryWalletTransactionResult result = shop.ProcessPurchase(purchase, 1);
            return result switch
            {
                InventoryWalletTransactionResult.Success => (true, $"Bought {name}. It is in your bank now."),
                InventoryWalletTransactionResult.CantAffordCurrencies => (false, "Not enough currency."),
                InventoryWalletTransactionResult.CantAffordItems => (false, "Missing some of the items it costs."),
                InventoryWalletTransactionResult.NotEnoughInventorySpace => (false, "Your bank is full."),
                InventoryWalletTransactionResult.RequirementsNotMet => (false, "Its requirements are not met yet."),
                _ => (false, "The shop refused: " + result + "."),
            };
        });
    }

    // A recipe's ingredients, whatever its class calls them.
    static RecipeIngredients? IngredientsOf(object owner) =>
        owner.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(p => p.PropertyType == typeof(RecipeIngredients) && p.GetIndexParameters().Length == 0)
            .Select(p => { try { return p.GetValue(owner) as RecipeIngredients; } catch { return null; } })
            .FirstOrDefault(r => r != null && (r.Items.Count > 0 || r.Currencies.Count > 0));

    /// <summary>"1,000 GP, 2 Dawnsteel Bar (have 0)" with what you cannot cover in red.</summary>
    public static string CostText(RecipeIngredients costs, ShopComponent shop)
    {
        var parts = new List<string>();
        foreach (CurrencyQuantity c in costs.Currencies)
        {
            long have = shop.Wallet.GetQuantity(c.Currency);
            string text = $"{c.Quantity:N0} {NameOf(c.Currency)}";
            parts.Add(have >= c.Quantity ? text : Red(text) + Dim($" (have {have:N0})"));
        }
        foreach (ItemQuantity i in costs.Items)
        {
            int have = shop.Inventory.GetQuantity(i.Item);
            string text = $"{i.Quantity:N0} {i.Item.DisplayName.GetPluralText(i.Quantity)}";
            parts.Add(have >= i.Quantity ? text + Dim($" ({have:N0})") : Red(text) + Dim($" (have {have:N0})"));
        }
        return parts.Count == 0 ? Dim("free") : string.Join(Dim(", "), parts);
    }

    public static string Red(string s) => "[color=#eb736a]" + Escape(s) + "[/color]";
    public static string Dim(string s) => "[color=#a6abb8]" + Escape(s) + "[/color]";
    public static string Escape(string s) => s.Replace("[", "[lb]");

    /// <summary>Condition descriptions are BBCode with inline icons ("[img]res://...png[/img] Smithing Level 80");
    /// keep only the words.</summary>
    public static string StripTags(string s)
    {
        s = System.Text.RegularExpressions.Regex.Replace(s, @"\[img[^\]]*\].*?\[/img\]", "");
        s = System.Text.RegularExpressions.Regex.Replace(s, @"\[[^\]]*\]", "");
        return s.Trim();
    }

    // ---------------------------------------------------------------- skills

    static Func<string?>? StarterFor(Game game, ActionComponent action, object owner) => action switch
    {
        ArtisanActionComponent c => RecipeStarter(game, c, owner),
        CookingActionComponent c => RecipeStarter(game, c, owner),
        FiremakingActionComponent c => RecipeStarter(game, c, owner),
        HerbloreActionComponent c => RecipeStarter(game, c, owner),
        WoodcuttingActionComponent c when c.Trees.FirstOrDefault(t => ReferenceEquals(t.Key, owner)).Value is { } tree =>
            () => Run(game, c, () => c.SelectTree(tree)),
        MiningActionComponent c when c.Rocks.FirstOrDefault(r => ReferenceEquals(r.Key, owner)).Value is { } rock =>
            () => Run(game, c, () => c.SelectRock(rock)),
        FishingActionComponent c when c.Locations.Values.SelectMany(l => l.Recipes).FirstOrDefault(r => ReferenceEquals(r.Recipe, owner)) is { } fish =>
            () => Run(game, c, () => { c.SetCurrentLocation(fish.ActiveLocation); c.SelectRecipe(fish); }),
        ThievingActionComponent c when c.ActiveRecipes.FirstOrDefault(r => ReferenceEquals(r.Key, owner)).Value is { } target =>
            () => Run(game, c, () => c.TryStartActiveRecipe(target), owner),
        _ => null,
    };

    static Func<string?>? RecipeStarter<TRecipe, TActive>(Game game, CraftingActionComponent<TRecipe, TActive> c, object owner)
        where TRecipe : class, ICraftingRecipe, INamespacedDataClass<TRecipe> where TActive : class, IActiveCraftingRecipe
    {
        if (owner is not TRecipe recipe || !c.ActiveRecipes.TryGetValue(recipe, out TActive? active)) return null;
        return () => Run(game, c, () =>
        {
            c.SelectRecipe(active);
            // The game ignores selecting a recipe that is still locked; starting then would make the previous one.
            if (ReferenceEquals(c.SelectedRecipe, active)) c.TryStart();
        }, owner);
    }

    // Stops what is running, does the skill's own select, and reports whether it took.
    static string? Run(Game game, ActionComponent action, Action select, object? recipe = null)
    {
        game.ActionManager.TryStopActive(force: true);
        select();
        if (!action.IsStarted) return "The game did not start it (a requirement or materials are missing).";
        if (recipe != null) ShowCategory(action, recipe);
        ShowPage(game, action.Entity);
        return null;
    }

    /// <summary>Skills with tabs keep the open one as their selected category (Smithing's "Smelting", Thieving's
    /// location). Select the recipe's, as the game's own buttons do (ThievingActionComponent.JumpToRecipe), so the
    /// screen opens where the recipe is. Read by name: the categorized skills share no common non-generic type.</summary>
    static void ShowCategory(ActionComponent action, object recipe)
    {
        object? category = recipe.GetType().GetProperty("Category")?.GetValue(recipe);
        if (category == null) return;
        Type type = action.GetType();
        var categories = (type.GetProperty("ActiveCategories") ?? type.GetProperty("ActiveLocations"))?.GetValue(action) as System.Collections.IDictionary;
        if (categories == null || !categories.Contains(category) || categories[category] is not { } active) return;
        type.GetMethods().FirstOrDefault(m => m.Name == "SelectCategory" && m.GetParameters() is { Length: 1 } p && p[0].ParameterType.IsInstanceOfType(active))
            ?.Invoke(action, new[] { active });
    }

    /// <summary>Switches the screen to the entity's page, the way the game opens the running skill on start
    /// (GameView.OpenInitialPage): the page shares the entity's id.</summary>
    static void ShowPage(Game game, GameEntity entity)
    {
        if (game.Data.TryGetObject<EntityPage>(entity.Id, out EntityPage? page) && page != null)
            GameAccess.FindGameView()?.SetCurrentPage(page);
    }

    // ---------------------------------------------------------------- combat

    static (string Place, Func<string?>? Go) EnemyStarter(Game game, Enemy enemy)
    {
        if (!game.Entities.TryGetObjectById("MelvorBase:Combat", out GameEntity? e) || e is not CombatEntity combat) return ("", null);
        CombatActionComponent? fight = combat.Components.Values.OfType<CombatActionComponent>().FirstOrDefault();
        CombatArea? area = combat.Areas.ActiveAreas.Keys.OfType<CombatArea>().FirstOrDefault(a => a.Enemies.Contains(enemy));
        if (area != null && fight != null)
            return (area.DisplayName.Text, () =>
            {
                if (!area.UnlockRequirements.AreMet) return $"{area.DisplayName.Text} is still locked.";
                if (!enemy.Requirements.AreMet) return $"{NameOf(enemy)} is still locked.";
                game.ActionManager.TryStopActive(force: true);
                combat.Areas.SelectEnemy(area, enemy);
                if (!fight.IsStarted) fight.TryStart();
                if (!fight.IsStarted) return "The game did not start the fight.";
                ShowPage(game, combat);
                return null;
            });
        Dungeon? dungeon = combat.Areas.ActiveAreas.Keys.OfType<Dungeon>()
            .FirstOrDefault(d => d.Enemies.Any(wave => wave.Enemies.Any(w => ReferenceEquals(w.Enemy, enemy))));
        if (dungeon != null) return ("in the " + dungeon.DisplayName.Text + " dungeon", DungeonStarter(game, dungeon));
        return ("", null);
    }

    // Starts a dungeon the way the game's own Fight button does (CombatAreaInfoPanel): select it, then fight.
    static Func<string?>? DungeonStarter(Game game, Dungeon dungeon)
    {
        if (!game.Entities.TryGetObjectById("MelvorBase:Combat", out GameEntity? e) || e is not CombatEntity combat) return null;
        CombatActionComponent? fight = combat.Components.Values.OfType<CombatActionComponent>().FirstOrDefault();
        if (fight == null || !combat.Areas.ActiveAreas.ContainsKey(dungeon)) return null;
        return () =>
        {
            if (!dungeon.UnlockRequirements.AreMet)
                return $"{dungeon.DisplayName.Text} is still locked: " + string.Join(", ", dungeon.UnlockRequirements.Conditions.Where(c => !c.IsMet).Select(c => StripTags(c.GetDescription(false, false)))) + ".";
            game.ActionManager.TryStopActive(force: true);
            combat.Areas.SelectDungeon(dungeon);
            if (!fight.IsStarted) fight.TryStart();
            if (!fight.IsStarted) return "The game did not start the dungeon.";
            ShowPage(game, combat);
            return null;
        };
    }

    // ---------------------------------------------------------------- names

    /// <summary>The game object's display name, whichever kind of name it carries.</summary>
    public static string NameOf(object owner)
    {
        object? name = owner.GetType().GetProperty("DisplayName", BindingFlags.Public | BindingFlags.Instance)?.GetValue(owner);
        switch (name)
        {
            case null: break;
            case string s: return s;
            default:
                if (name.GetType().GetProperty("Text")?.GetValue(name) is string text) return text;
                if (name.GetType().GetMethod("GetPluralText", new[] { typeof(int) })?.Invoke(name, new object[] { 1 }) is string plural) return plural;
                break;
        }
        return owner.GetType().GetProperty("Id")?.GetValue(owner) as string ?? owner.GetType().Name;
    }

    // "ShopPurchase" -> "Shop purchase", "ChestItem" -> "Chest item"
    static string Pretty(string typeName)
    {
        var sb = new System.Text.StringBuilder();
        foreach (char c in typeName)
        {
            if (char.IsUpper(c) && sb.Length > 0) sb.Append(' ').Append(char.ToLowerInvariant(c));
            else sb.Append(c);
        }
        return sb.ToString();
    }
}
