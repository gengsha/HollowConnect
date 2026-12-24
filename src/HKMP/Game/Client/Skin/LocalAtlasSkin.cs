using System.Collections.Generic;
using UnityEngine;

namespace Hkmp.Game.Client.Skin;

// Keep native material references so a partial pack or a switch to default restores every atlas.
internal sealed class LocalAtlasSkin {
    private readonly List<(Material Material, Texture Native, string File)> _materials = new();
    private readonly HashSet<Material> _seen = new();

    internal void Apply(HeroController hero, string id) {
        var animator = hero.GetComponent<tk2dSpriteAnimator>();
        TrackClip(animator?.GetClipByName("Idle"), "Knight.png");
        TrackClip(animator?.GetClipByName("Sprint"), "Sprint.png");
        var spells = hero.transform.Find("Spells");
        TrackSprite(spells?.Find("Scr Heads"), "Wraiths.png");
        TrackSprite(spells?.Find("Scr Base"), "Wraiths.png");
        TrackSprite(spells?.Find("Scr Heads 2"), "VoidSpells.png");
        TrackSprite(spells?.Find("Scr Base 2"), "VoidSpells.png");
        // Unity6 uses a different HUD atlas layout. Legacy skin textures can
        // place fully transparent pixels under the native mask sprites.
#if !HOLLOW_UNITY6
        if (GameCameras.instance != null && GameCameras.instance.hudCanvas != null) {
            ApplySoulOrb(id);
            foreach (var sprite in GameCameras.instance.hudCanvas.GetComponentsInChildren<tk2dSprite>(true)) {
                if (sprite.name == "Health 1") {
                    TrackDefinition(sprite.GetCurrentSpriteDef(), "Hud.png");
                    break;
                }
            }
        }
#endif
        foreach (var (material, native, file) in _materials) {
            if (material == null) continue;
            var replacement = string.IsNullOrEmpty(id) ? null : AtlasSkinPacks.GetTexture(id, file);
            var texture = replacement ?? native;
            if (material.mainTexture == texture) continue;
            material.mainTexture = texture;
            if (replacement != null) CustomKnightSkinBridge.RegisterAtlas(replacement, file, native);
        }
    }

#if !HOLLOW_UNITY6
    private SpriteRenderer _orb, _pulse;
    private bool _pulseWasHidden;
    private Sprite _nativeOrb, _skinOrb;

    // The full overlay is a separate Unity sprite, not part of the tk2d HUD.
    // Leave visibility, fill timing and soul gain/loss to the native HUD FSM.
    private void ApplySoulOrb(string id) {
        var texture = string.IsNullOrEmpty(id) ? null : AtlasSkinPacks.GetTexture(id, "OrbFull.png");
        if (texture == null) { RestoreSoulOrb(); return; }
        foreach (var renderer in GameCameras.instance.hudCanvas.GetComponentsInChildren<SpriteRenderer>(true)) {
            if (renderer.name != "Orb Full" || renderer.sprite == null) continue;
            if (_orb != renderer || _skinOrb == null || _skinOrb.texture != texture) {
                RestoreSoulOrb();
                _orb = renderer;
                _nativeOrb = renderer.sprite;
                // The vanilla white glow would cover the custom artwork. Keep its
                // animation running so switching back mid-pulse is reversible.
                _pulse = renderer.transform.Find("Pulse Sprite")?.GetComponent<SpriteRenderer>();
                if (_pulse != null) {
                    _pulseWasHidden = _pulse.forceRenderingOff;
                    _pulse.forceRenderingOff = true;
                }
                _skinOrb = Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height),
                    new Vector2(.5f, .5f), _nativeOrb.pixelsPerUnit, 0, SpriteMeshType.FullRect);
            }
            renderer.sprite = _skinOrb;
            return;
        }
    }

    internal void RestoreSoulOrb() {
        if (_pulse != null) _pulse.forceRenderingOff = _pulseWasHidden;
        _pulse = null;
        if (_skinOrb == null) return;
        if (_orb != null && _orb.sprite == _skinOrb) _orb.sprite = _nativeOrb;
        Object.Destroy(_skinOrb);
        _orb = null;
        _nativeOrb = _skinOrb = null;
    }
#endif

    private void TrackClip(tk2dSpriteAnimationClip clip, string file) {
        if (clip?.frames == null) return;
        var collections = new HashSet<tk2dSpriteCollectionData>();
        foreach (var frame in clip.frames) {
            var collection = frame?.spriteCollection;
            if (collection?.spriteDefinitions == null || !collections.Add(collection)) continue;
            foreach (var definition in collection.spriteDefinitions) TrackDefinition(definition, file);
        }
    }

    private void TrackSprite(Transform target, string file) {
        if (target == null) return;
        TrackDefinition(target.GetComponent<tk2dBaseSprite>()?.GetCurrentSpriteDef(), file);
    }

    private void TrackDefinition(tk2dSpriteDefinition definition, string file) {
        TrackMaterial(definition?.material, file);
        TrackMaterial(definition?.materialInst, file);
    }

    private void TrackMaterial(Material material, string file) {
        if (material == null || material.mainTexture == null || !_seen.Add(material)) return;
        var native = CustomKnightSkinBridge.GetDefaultSkinTexture(file) ?? material.mainTexture;
        _materials.Add((material, native, file));
        CustomKnightSkinBridge.RegisterAtlas(native, file, native);
    }
}
