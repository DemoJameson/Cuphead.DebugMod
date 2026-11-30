using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
#if !v1_0 && !v1_1
using UnityEngine.U2D;
#endif

namespace BepInEx.CupheadDebugMod.Menu;

/// <summary>Loads the game's equipment sprites without waiting for a map or HUD to request them.</summary>
internal static class EquipmentIcons {
#if !v1_0 && !v1_1
    private sealed class LoaderHost : MonoBehaviour {
    }

    private static LoaderHost loaderHost;
#endif
    private static readonly Dictionary<Weapon, Sprite> weaponIcons = new Dictionary<Weapon, Sprite>();
    private static readonly Dictionary<Super, Sprite> superIcons = new Dictionary<Super, Sprite>();
    private static readonly Dictionary<Charm, Sprite> charmIcons = new Dictionary<Charm, Sprite>();
    private static readonly List<Action> loadCallbacks = new List<Action>();
    private static bool loaded;
    private static bool loading;
#if !v1_0 && !v1_1
    private static int pendingAtlases;
#endif
#if !v1_0 && !v1_1
    private static SpriteAtlas defaultAtlas;
#endif
#if v1_3
    private static SpriteAtlas dlcAtlas;
#endif

    internal static void EnsureLoaded(Action onLoaded = null) {
        if (loaded) {
            if (onLoaded != null) {
                onLoaded();
            }
            return;
        }
        if (onLoaded != null) {
            loadCallbacks.Add(onLoaded);
        }
        if (loading) {
            return;
        }

        loading = true;
#if v1_0 || v1_1
        PopulateIcons();
        loaded = true;
        loading = false;
        InvokeLoadCallbacks();
#else
        pendingAtlases = 1;
#if v1_3
        pendingAtlases++;
#endif
        try {
            StartAtlasLoad("Equip_Icons", atlas => {
                defaultAtlas = atlas;
                OnAtlasLoaded();
            });
#if v1_3
            StartAtlasLoad("Equip_Icons_DLC", atlas => {
                dlcAtlas = atlas;
                OnAtlasLoaded();
            });
#endif
        } catch (Exception) {
            loading = false;
            pendingAtlases = 0;
            loadCallbacks.Clear();
        }
#endif
    }

    internal static Sprite GetWeapon(Weapon weapon) {
        EnsureLoaded();
        Sprite sprite;
        return weaponIcons.TryGetValue(weapon, out sprite) ? sprite : null;
    }

    internal static Sprite GetSuper(Super super) {
        EnsureLoaded();
        Sprite sprite;
        return superIcons.TryGetValue(super, out sprite) ? sprite : null;
    }

    internal static Sprite GetCharm(Charm charm) {
        EnsureLoaded();
        Sprite sprite;
        return charmIcons.TryGetValue(charm, out sprite) ? sprite : null;
    }

    private static void PopulateIcons() {
        weaponIcons.Clear();
        superIcons.Clear();
        charmIcons.Clear();
        foreach (Weapon weapon in EquipmentCatalog.Weapons) {
#if v1_3
            Sprite icon = LoadSprite(WeaponProperties.GetIconPath(weapon), IsDlcWeapon(weapon));
#else
            Sprite icon = LoadSprite(WeaponProperties.GetIconPath(weapon), false);
#endif
            weaponIcons[weapon] = icon;
        }
        foreach (Super super in EquipmentCatalog.Supers) {
            superIcons[super] = LoadSprite(WeaponProperties.GetIconPath(super), false);
        }
        foreach (Charm charm in EquipmentCatalog.Charms) {
            charmIcons[charm] = LoadCharmSprite(charm);
        }
    }

#if !v1_0 && !v1_1
    private static void StartAtlasLoad(string name, Action<SpriteAtlas> onLoaded) {
        if (loaderHost == null) {
            GameObject host = new GameObject("DebugModEquipmentIconLoader");
            UnityEngine.Object.DontDestroyOnLoad(host);
            loaderHost = host.AddComponent<LoaderHost>();
        }
#if v1_3
        Coroutine request = AssetLoader<SpriteAtlas>.LoadAsset(name, AssetLoaderOption.PersistInCache());
#else
        Coroutine request = AssetLoader<SpriteAtlas>.LoadAsset(name, AssetLoaderOptions.PersistInCache);
#endif
        loaderHost.StartCoroutine(WaitForAtlas(name, request, onLoaded));
    }

    private static IEnumerator WaitForAtlas(string name, Coroutine request, Action<SpriteAtlas> onLoaded) {
        yield return request;
        SpriteAtlas atlas = null;
        try {
            atlas = AssetLoader<SpriteAtlas>.GetCachedAsset(name);
        } catch (Exception) {
        }
        onLoaded(atlas);
    }

    private static void OnAtlasLoaded() {
        pendingAtlases--;
        if (pendingAtlases > 0) {
            return;
        }
        if (defaultAtlas == null) {
            loading = false;
            loadCallbacks.Clear();
            return;
        }
        PopulateIcons();
        loaded = true;
        loading = false;
        InvokeLoadCallbacks();
    }
#endif

    private static void InvokeLoadCallbacks() {
        if (loadCallbacks.Count == 0) {
            return;
        }
        List<Action> callbacks = new List<Action>(loadCallbacks);
        loadCallbacks.Clear();
        foreach (Action callback in callbacks) {
            callback();
        }
    }

    private static Sprite LoadCharmSprite(Charm charm) {
#if v1_3
        if (charm == Charm.charm_curse) {
            Sprite relic = LoadSprite("Icons/equip_icon_charm_curse_1", true);
            if (relic != null) {
                return relic;
            }
            return LoadSprite(WeaponProperties.GetIconPath(charm), true);
        }
        return LoadSprite(WeaponProperties.GetIconPath(charm), IsDlcCharm(charm));
#else
        return LoadSprite(WeaponProperties.GetIconPath(charm), false);
#endif
    }

    private static Sprite LoadSprite(string path, bool dlc) {
        if (string.IsNullOrEmpty(path) || path == "ERROR") {
            return null;
        }
        string fileName = Path.GetFileName(path);
        if (string.IsNullOrEmpty(fileName)) {
            return null;
        }
#if v1_0 || v1_1
        Sprite resourceSprite = Resources.Load<Sprite>(path);
        if (resourceSprite == null) {
            string[] suffixes = new[] { "_0000", "_0001", "_0002", "_0003" };
            foreach (string suffix in suffixes) {
                string candidate = path + suffix;
                resourceSprite = Resources.Load<Sprite>(candidate);
                if (resourceSprite != null) {
                    break;
                }
            }
        }
        return resourceSprite;
#else
#if v1_3
        SpriteAtlas atlas = dlc ? dlcAtlas : defaultAtlas;
#else
        SpriteAtlas atlas = defaultAtlas;
#endif
        Sprite atlasSprite = atlas != null ? atlas.GetSprite(fileName) : null;
        if (atlasSprite == null && atlas != null) {
            string[] suffixes = new[] { "_0000", "_0001", "_0002", "_0003" };
            foreach (string suffix in suffixes) {
                string candidate = fileName + suffix;
                atlasSprite = atlas.GetSprite(candidate);
                if (atlasSprite != null) {
                    break;
                }
            }
        }
        return atlasSprite;
#endif
    }

#if v1_3
    private static bool IsDlcWeapon(Weapon weapon) {
        return weapon == Weapon.level_weapon_crackshot ||
            weapon == Weapon.level_weapon_wide_shot ||
            weapon == Weapon.level_weapon_upshot;
    }

    private static bool IsDlcCharm(Charm charm) {
        return charm == Charm.charm_chalice ||
            charm == Charm.charm_curse ||
            charm == Charm.charm_healer;
    }
#endif
}
