using System;
using System.Collections.Generic;
using CurtainCall.Settings;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace CurtainCall.ArtDirection
{
    // A scene-local material pass. Leave the lighting, depth fade and renderer property blocks intact.
    internal sealed class SurfaceFinish : IDisposable
    {
        static readonly string[] RoomWalls =
        {
            "WallSurfaces", "DrumWall", "PassageWall", "GalleryWall", "BranchWall", "OuterWall",
            "WallPanel", "ApproachWall", "NorthWall", "SouthWall", "WestWall", "EastWall", "SideWall",
            "NorthWallLow", "NorthWallUpper", "ReturnWall", "SealWall", "CargoOuterReturn", "RestroomFace"
        };
        static readonly string[] RoomFloors =
        {
            "Floor", "Floor_BrokenConcrete", "FloorBrokenConcrete", "RoundFloor", "FloorArc", "GalleryFloor", "ApproachFloor",
            "BranchFloorCeiling", "PassageFloorCeiling", "DoorwayFloorInfill"
        };

        readonly List<GameObject> roots = new();
        readonly List<MeshRenderer> views = new();
        readonly List<Material> slots = new();
        readonly Dictionary<(Material source, bool escape), Material> finishes = new();
        readonly Dictionary<Material, Material> originals = new();
        readonly HashSet<MeshRenderer> changed = new();
        Shader backstage;

        // Only the thin green safety surfaces, never the underlying collision platforms.
        // The tightrope course can recreate them when a difficulty is selected.
        internal void ApplyDecks(Scene scene)
        {
            var shader = Resources.Load<Shader>("ArtDirection/Deck");
            if (!shader || !shader.isSupported) return;
            var floor = scene.name == GameSettings.Base.SpaceTransition.HumanCannonScene
                ? Resources.Load<Shader>("ArtDirection/StageFloor") : null;
            scene.GetRootGameObjects(roots);
            foreach (var root in roots)
            {
                root.GetComponentsInChildren(true, views);
                foreach (var view in views)
                {
                    if (!view || changed.Contains(view)) continue;
                    string label = view.name;
                    if (floor && floor.isSupported && label == "SM_Bld_Bunker_Concrete_Floor_01"
                        && view.transform.parent && view.transform.parent.name == "Deck")
                    {
                        view.GetSharedMaterials(slots);
                        if (slots.Count != 1 || !slots[0] || slots[0].name != "ConcreteFloorSurface") continue;
                        var src = slots[0];
                        if (!finishes.TryGetValue((src, false), out var floorPaint))
                        {
                            floorPaint = new Material(floor) { name = "Flight deck plates", hideFlags = HideFlags.DontSave };
                            finishes.Add((src, false), floorPaint);
                            originals.Add(floorPaint, src);
                        }
                        view.sharedMaterial = floorPaint;
                        changed.Add(view);
                        continue;
                    }
                    if (!label.EndsWith("SafeGround", StringComparison.Ordinal)
                        && !label.EndsWith("GreenGround", StringComparison.Ordinal)) continue;
                    view.GetSharedMaterials(slots);
                    if (slots.Count != 1 || !slots[0] || slots[0].shader.name != "Universal Render Pipeline/Lit") continue;
                    var paint = new Material(shader) { name = "Safety deck", hideFlags = HideFlags.DontSave };
                    var b = view.bounds;
                    paint.SetVector("_Bounds", new Vector4(b.center.x, b.center.z, b.extents.x, b.extents.z));
                    originals.Add(paint, slots[0]);
                    view.sharedMaterial = paint;
                    changed.Add(view);
                }
            }
            views.Clear();
            slots.Clear();
            roots.Clear();
        }

        internal bool MissingDeck()
        {
            if (changed.Count == 0) return true;
            foreach (var view in changed)
                if (!view) return true;
            return false;
        }

        internal int Apply(Scene scene)
        {
            if (!scene.IsValid() || !scene.isLoaded) return 0;
            var spaces = GameSettings.Base.SpaceTransition;
            bool escape = scene.name == spaces.EscapeRouteScene;
            if (!escape && scene.name != spaces.WaitingRoomScene) return 0;
            if (!escape && !backstage) backstage = Resources.Load<Shader>("ArtDirection/Backstage");
            int before = changed.Count;
            scene.GetRootGameObjects(roots);
            foreach (var root in roots)
            {
                if (root.name != (escape ? "EscapeCampaignFrame" : "배치")) continue;
                // Escape scenery can still be inactive while the loading curtain is closed.
                root.GetComponentsInChildren(true, views);
                foreach (var view in views)
                {
                    if (!view || changed.Contains(view)) continue;
                    view.GetSharedMaterials(slots);
                    bool dirty = false;
                    for (int i = 0; i < slots.Count; i++)
                    {
                        var src = slots[i];
                        if (!src) continue;
                        if (!finishes.TryGetValue((src, escape), out var paint))
                        {
                            paint = Finish(src, escape);
                            finishes.Add((src, escape), paint);
                            if (paint) originals.Add(paint, src);
                        }
                        if (!paint || !IsShell(view.name, escape, src)) continue;
                        if (!dirty && (view.GetComponentInParent<Rigidbody>(true) ||
                                      view.GetComponentInParent<Unity.Netcode.NetworkObject>(true))) break;
                        slots[i] = paint;
                        dirty = true;
                    }
                    if (!dirty) continue;
                    view.SetSharedMaterials(slots);
                    changed.Add(view);
                }
            }
            roots.Clear();
            views.Clear();
            slots.Clear();
            return changed.Count - before;
        }

        static bool IsShell(string name, bool escape, Material src)
        {
            if (escape)
            {
                // "Concrete remainder" is used by both floor and wall pieces, never by breach fragments.
                return name is "Concrete remainder" or "Concrete remainder fitted return" or "Corridor wall"
                    or "Connecting floor" or "Central concealed room floor" or "Central concealed room west wall"
                    or "Central concealed room east wall" or "관찰 공동 심부 바닥" or "심부 연속 외피"
                    or "연속 외피 북벽" or "연속 외피 서벽" or "북측 거대 전단벽"
                    || name.StartsWith("타설 콘크리트 벽", StringComparison.Ordinal)
                    || name.StartsWith("Continuous gallery ", StringComparison.Ordinal)
                    || name.StartsWith("ConcreteRemainder", StringComparison.Ordinal);
            }

            // Some nested prefabs keep dimension suffixes, e.g. Floor15x0x20p3.
            // Documents, debris and puzzle panels also use the room concrete materials.
            bool floor = src.name is "LA_FloorConcrete" or "V4_Floor_WetConcrete";
            foreach (string key in floor ? RoomFloors : RoomWalls)
                if (name.StartsWith(key, StringComparison.Ordinal) &&
                    (name.Length == key.Length || char.IsDigit(name[key.Length]))) return true;
            return false;
        }

        Material Finish(Material src, bool escape)
        {
            if (!src.shader || src.renderQueue >= 2500) return null;
            string label = src.name;
            bool factory = escape && src.shader.name == "CurtainCall/Escape/FactoryConcrete";
            bool floor;
            if (factory)
            {
                if (label is not ("factory-concrete" or "factory-floor" or "factory-recess")) return null;
                floor = src.GetFloat("_Floor") > .5f;
            }
            else
            {
                if (src.shader.name != "Universal Render Pipeline/Lit") return null;
                floor = escape ? label == "escape-V4_Floor_WetConcrete"
                               : label is "LA_FloorConcrete" or "V4_Floor_WetConcrete";
                bool wall = escape ? label == "escape-V4_Wall_DamagedConcrete"
                                  : label is "LA_WallConcrete" or "LA_ConcreteRough" or "V5_Vault_Concrete" or "LA_WallCementRust";
                if (!floor && !wall) return null;
            }

            var paint = new Material(src) { name = label + " • Venue", hideFlags = HideFlags.DontSave };
            if (!escape && backstage && backstage.isSupported)
            {
                paint.shader = backstage;
                paint.SetFloat("_IsFloor", floor ? 1 : 0);
            }
            // Preserve authored brightness differences; broaden the grain and tame the fine normal detail.
            Color tint = escape ? new Color(.91f, .98f, 1.02f)
                : floor ? new Color(.84f, .87f, .86f) : new Color(.73f, .86f, .85f);
            paint.SetColor("_BaseColor", src.GetColor("_BaseColor") * tint);
            paint.SetFloat("_BumpScale", Mathf.Min(src.GetFloat("_BumpScale"), floor ? .14f : .08f));
            paint.SetFloat("_Smoothness", floor ? .23f : .065f);
            if (factory) paint.SetFloat("_TileScale", src.GetFloat("_TileScale") * .68f);
            else paint.SetTextureScale("_BaseMap", src.GetTextureScale("_BaseMap") * .68f);
            return paint;
        }

        public void Dispose()
        {
            foreach (var view in changed)
            {
                if (!view) continue;
                view.GetSharedMaterials(slots);
                bool dirty = false;
                for (int i = 0; i < slots.Count; i++)
                {
                    if (!slots[i] || !originals.TryGetValue(slots[i], out var src)) continue;
                    slots[i] = src;
                    dirty = true;
                }
                if (dirty) view.SetSharedMaterials(slots);
            }
            foreach (var paint in originals.Keys)
            {
                if (!paint) continue;
                if (Application.isPlaying) UnityEngine.Object.Destroy(paint);
                else UnityEngine.Object.DestroyImmediate(paint);
            }
            changed.Clear();
            slots.Clear();
            originals.Clear();
            finishes.Clear();
        }
    }
}
