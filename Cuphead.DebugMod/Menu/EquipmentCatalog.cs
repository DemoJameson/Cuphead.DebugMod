using System;
using BepInEx.CupheadDebugMod.Components;

namespace BepInEx.CupheadDebugMod.Menu;

/// <summary>The valid equipment shown by the game's own equip menu, in its display order.</summary>
internal static class EquipmentCatalog {
    internal static readonly Weapon[] Weapons = new[]
    {
        Weapon.level_weapon_peashot,
        Weapon.level_weapon_spreadshot,
        Weapon.level_weapon_homing,
        Weapon.level_weapon_bouncer,
        Weapon.level_weapon_charge,
        Weapon.level_weapon_boomerang,
#if v1_3
        Weapon.level_weapon_crackshot,
        Weapon.level_weapon_wide_shot,
        Weapon.level_weapon_upshot
#endif
    };

    internal static readonly Super[] Supers = new[]
    {
        Super.level_super_beam,
        Super.level_super_invincible,
        Super.level_super_ghost
    };

    internal static readonly Charm[] Charms = new[]
    {
        Charm.charm_health_up_1,
        Charm.charm_super_builder,
        Charm.charm_smoke_dash,
        Charm.charm_parry_plus,
        Charm.charm_health_up_2,
        Charm.charm_parry_attack,
#if v1_3
        Charm.charm_chalice,
        Charm.charm_curse,
        Charm.charm_healer
#endif
    };

    internal static int WeaponColumns {
        get {
#if v1_3
            return 5;
#else
            return 3;
#endif
        }
    }

    internal static int CharmColumns {
        get {
#if v1_3
            return 5;
#else
            return 3;
#endif
        }
    }

    internal static string WeaponName(Weapon weapon) {
        string localized = WeaponProperties.GetDisplayName(weapon);
        if (!string.IsNullOrEmpty(localized) && localized != "ERROR") {
            return localized;
        }
        LoadoutEntryData entry;
        return LevelSelectList_SetupList_Patch.WeaponEntries.TryGetValue(weapon, out entry)
            ? entry.name
            : Humanize(weapon.ToString());
    }

    internal static string SuperName(Super super) {
        string localized = WeaponProperties.GetDisplayName(super);
        if (!string.IsNullOrEmpty(localized) && localized != "ERROR") {
            return localized;
        }
        LoadoutEntryData entry;
        if (LevelSelectList_SetupList_Patch.SuperEntries.TryGetValue(super, out entry)) {
            return StripOrderPrefix(entry.name);
        }
        return Humanize(super.ToString());
    }

    internal static string CharmName(Charm charm) {
#if v1_3
        if (charm == Charm.charm_curse) {
            return "Relic";
        }
#endif
        string localized = WeaponProperties.GetDisplayName(charm);
        if (!string.IsNullOrEmpty(localized) && localized != "ERROR") {
            return localized;
        }
        LoadoutEntryData entry;
        return LevelSelectList_SetupList_Patch.CharmEntries.TryGetValue(charm, out entry)
            ? entry.name
            : Humanize(charm.ToString());
    }

    private static string StripOrderPrefix(string name) {
        int separator = name.IndexOf(" - ", StringComparison.Ordinal);
        if (separator <= 0) {
            return name;
        }
        int order;
        return int.TryParse(name.Substring(0, separator), out order)
            ? name.Substring(separator + 3)
            : name;
    }

    private static string Humanize(string value) {
        value = value.Replace("level_", string.Empty)
            .Replace("weapon_", string.Empty)
            .Replace("super_", string.Empty)
            .Replace("charm_", string.Empty)
            .Replace('_', ' ');
        if (value.Length == 0) {
            return value;
        }
        return char.ToUpperInvariant(value[0]) + value.Substring(1);
    }
}
