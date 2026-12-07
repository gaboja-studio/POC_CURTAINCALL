using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace CurtainCall.CharacterArt.Editor
{
    internal static class FixedPerformerMotions
    {
        const string Parent = "Assets/_ThirdParty/CharacterArt/FixedPerformers/Game";
        const string Folder = Parent + "/FixedMotion";
        static readonly string[] Digits = { "Thumb", "Index", "Middle", "Ring", "Little" };

        // Keep the body performance, gameplay timings, events and existing jump overrides.
        // The fixed gloves have articulated digits and the mask moves as a rigid shell.
        public static RuntimeAnimatorController Build(RuntimeAnimatorController source)
        {
            if (!AssetDatabase.IsValidFolder(Folder))
                AssetDatabase.CreateFolder(Parent, "FixedMotion");
            string path = Folder + "/FixedPerformer.overrideController";
            var inherited = source as AnimatorOverrideController;
            var original = inherited ? inherited.runtimeAnimatorController : source;
            var controller = AssetDatabase.LoadAssetAtPath<AnimatorOverrideController>(path);
            if (!controller)
            {
                controller = new AnimatorOverrideController(original);
                AssetDatabase.CreateAsset(controller, path);
            }
            controller.runtimeAnimatorController = original;
            var clips = new List<KeyValuePair<AnimationClip, AnimationClip>>();
            (inherited ? inherited : controller).GetOverrides(clips);
            var hangStates = new Dictionary<AnimationClip,string>();
            void ReadStates(AnimatorStateMachine machine)
            {
                foreach (var child in machine.states)
                {
                    string state = child.state.name;
                    if (child.state.motion is AnimationClip motion &&
                        (state == "Hanging" || state.StartsWith("RopeHang", StringComparison.Ordinal)))
                        hangStates[motion] = state;
                }
                foreach (var child in machine.stateMachines) ReadStates(child.stateMachine);
            }
            if (original is AnimatorController stateController)
                foreach (var layer in stateController.layers) ReadStates(layer.stateMachine);
            int idleCount = 0;
            int hangCount = 0;
            for (int i = 0; i < clips.Count; i++)
            {
                var key = clips[i].Key;
                bool idle = key.name == "Idle";
                bool hang = hangStates.TryGetValue(key,out string stateName);
                if (!idle && !hang) continue;
                var input = inherited && clips[i].Value ? clips[i].Value : key;
                var output = PrepareClip(input, hang ? stateName : key.name, hang);
                clips[i] = new KeyValuePair<AnimationClip, AnimationClip>(key, output);
                if (idle) idleCount++;
                if (hang) hangCount++;
            }
            if (idleCount == 0 || hangCount == 0)
                throw new InvalidOperationException("The fixed performer controller needs Idle and Hanging motion bindings.");
            controller.ApplyOverrides(clips);
            EditorUtility.SetDirty(controller);
            AssetDatabase.SaveAssetIfDirty(controller);
            return controller;
        }

        static AnimationClip PrepareClip(AnimationClip source, string key, bool grip)
        {
            string name = "Fixed" + key;
            string path = Path.Combine(Folder, name + ".anim").Replace('\\','/');
            var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
            if (!clip)
            {
                clip = new AnimationClip();
                AssetDatabase.CreateAsset(clip, path);
            }
            EditorUtility.CopySerialized(source, clip);
            clip.name = name;
            var bindings = new List<EditorCurveBinding>();
            var curves = new List<AnimationCurve>();
            float duration = Mathf.Max(source.length, 1f/30f);
            // Sample at the source rate and keep the first/last offset identical on loops.
            int frames = Mathf.Max(2, Mathf.CeilToInt(duration * source.frameRate));
            void Shape(string property, Func<float,float,float> evaluate)
            {
                var binding = EditorCurveBinding.FloatCurve("", typeof(Animator), property);
                var basis = AnimationUtility.GetEditorCurve(source, binding);
                var keys = new Keyframe[frames+1];
                for (int f = 0; f <= frames; f++)
                {
                    float phase = (float)f/frames;
                    float time = duration*phase;
                    float value = evaluate(basis?.Evaluate(time) ?? 0f, phase);
                    keys[f] = new Keyframe(time, Mathf.Clamp(value,-1f,1f));
                }
                var curve = new AnimationCurve(keys);
                for (int f = 0; f < keys.Length; f++) curve.SmoothTangents(f, 0f);
                bindings.Add(binding);
                curves.Add(curve);
            }

            foreach (string side in new[]{"Left","Right"})
                for (int digit=0; digit<Digits.Length; digit++)
                    for (int joint=1; joint<=3; joint++)
                    {
                        float target = grip
                            ? (digit == 0 ? -.30f : -.54f) * (joint==2 ? 1f : .78f)
                            : -.04f - digit*.025f;
                        float blend = grip ? .48f : .24f;
                        Shape($"{side}Hand.{Digits[digit]}.{joint} Stretched",
                            (basis,phase) => Mathf.Lerp(basis,target,blend));
                    }
            if (!grip)
            {
                // The collar and clavicles stay quiet while the head glances and returns.
                Shape("Neck Turn Left-Right", (basis,phase) =>
                    basis + .024f*Mathf.Sin(2*Mathf.PI*phase));
                Shape("Head Turn Left-Right", (basis,phase) =>
                    basis + .040f*Mathf.Sin(2*Mathf.PI*phase));
            }
            AnimationUtility.SetEditorCurves(clip,bindings.ToArray(),curves.ToArray());
            EditorUtility.SetDirty(clip);
            AssetDatabase.SaveAssetIfDirty(clip);
            return clip;
        }
    }
}
