using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace CurtainCall.CharacterArt.Editor
{
    sealed class FixedPerformerImport : AssetPostprocessor
    {
        internal const string Game = "Assets/_ThirdParty/CharacterArt/FixedPerformers/Game/";
        internal static readonly string[] Names = { "Penguin", "Seal", "Cat", "Monkey" };
        bool IsPerformer => Names.Any(n => assetPath == Game + n + ".fbx");

        void OnPreprocessModel()
        {
            if (!IsPerformer) return;
            var importer = (ModelImporter)assetImporter;
            importer.animationType = ModelImporterAnimationType.Human;
            importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            importer.optimizeGameObjects = false;
            importer.isReadable = true;
            importer.importAnimation = false;
            importer.generateSecondaryUV = false;
            importer.meshCompression = ModelImporterMeshCompression.Off;
            importer.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
            importer.materialLocation = ModelImporterMaterialLocation.InPrefab;
            importer.materialName = ModelImporterMaterialName.BasedOnMaterialName;
        }

        void OnPostprocessModel(GameObject root)
        {
            if (!IsPerformer) return;
            var skins = root.GetComponentsInChildren<SkinnedMeshRenderer>(true).ToDictionary(r => r.name);
            Vector3 Center(string key)
            {
                var cap = skins[key];
                return cap.transform.TransformPoint(cap.sharedMesh.bounds.center);
            }
            // Model-space metres, independent of the scale applied later to the prefab.
            var pairs = new[] { ("End0","End1"), ("MidEnd0","MidEnd1"), ("End2","End3"), ("MidEnd2","MidEnd3") };
            var joints = pairs.Select(p => (Center(p.Item1), Center(p.Item2))).ToArray();
            foreach (var skin in skins.Values)
            {
                var mesh = skin.sharedMesh;
                var points = mesh.vertices.Select(skin.transform.TransformPoint).ToArray();
                var aux = new List<Vector4>();
                mesh.GetUVs(1, aux);
                if (aux.Count == 0) aux.AddRange(points.Select(p => new Vector4(0, p.y, p.x, p.z)));
                // Modular cloth uses UV1.x for the dye mask. Fixed textiles never take lobby dye.
                mesh.SetUVs(1, aux.Select(v => new Vector4(0, v.y, v.z, v.w)).ToList());
                for (int i = 0; i < joints.Length; i++)
                {
                    var uv = new List<Vector2>();
                    mesh.GetUVs(i + 2, uv);
                    if (uv.Count != 0) continue;
                    var (left, right) = joints[i];
                    mesh.SetUVs(i + 2, points.Select(p => new Vector2(Vector3.Distance(p,left), Vector3.Distance(p,right))).ToList());
                }
            }
        }
    }
}
