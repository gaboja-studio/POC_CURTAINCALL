using System;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace CurtainCall.CharacterArt.Editor
{
    internal static class PerformerJumpClips
    {
        const string Source = "Assets/_ThirdParty/Kevin Iglesias/Human Animations/Animations/Male/Movement/Jump/HumanM@Jump01.fbx";

        public static RuntimeAnimatorController For(RuntimeAnimatorController original, string folder)
        {
            var source = AssetDatabase.LoadAllAssetsAtPath(Source).OfType<AnimationClip>()
                .Single(c => !c.name.StartsWith("__preview", StringComparison.Ordinal));
            string path = folder + "PerformerJump.overrideController";
            var controller = AssetDatabase.LoadAssetAtPath<AnimatorOverrideController>(path);
            if (!controller)
            {
                controller = new AnimatorOverrideController(original);
                AssetDatabase.CreateAsset(controller, path);
            }
            controller.runtimeAnimatorController = original;
            // The gameplay motor owns height. Keep the takeoff, air and impact gestures in place.
            Set("JumpStart", 6, t => Mathf.Lerp(0f, 7f, t), false);
            Set("JumpLoop", 24, t => 7f + 3.8f * (.5f - .5f * Mathf.Cos(t * Mathf.PI * 2f)), true);
            Set("JumpLand", 15, t => Mathf.Lerp(31.5f, 46f, t), false);
            EditorUtility.SetDirty(controller);
            return controller;

            void Set(string state, int frames, Func<float,float> sourceFrame, bool loop)
            {
                string clipPath = folder + "Performer" + state + ".anim";
                var result = AssetDatabase.LoadAssetAtPath<AnimationClip>(clipPath);
                if (!result)
                {
                    result = new AnimationClip { name = "Performer" + state };
                    AssetDatabase.CreateAsset(result, clipPath);
                }
                result.frameRate = 30;
                var bindings = AnimationUtility.GetCurveBindings(source);
                var curves = new AnimationCurve[bindings.Length];
                for (int i = 0; i < bindings.Length; i++)
                {
                    var input = AnimationUtility.GetEditorCurve(source, bindings[i]);
                    var keys = new Keyframe[frames+1];
                    for (int f = 0; f <= frames; f++)
                    {
                        float t = f/(float)frames;
                        float value = input.Evaluate(sourceFrame(t)/source.frameRate);
                        string channel = bindings[i].propertyName;
                        if (channel == "RootT.x" || channel == "RootT.z") value = input.Evaluate(0);
                        if (channel == "RootT.y" && loop) value = input.Evaluate(7/source.frameRate);
                        // Bring the elbows near the ribs and counterbalance the leading knee.
                        float reach = loop ? 1f : state == "JumpStart" ? t : 1f-t;
                        float offset = channel switch
                        {
                            "Left Forearm Stretch" => -.41f,
                            "Right Forearm Stretch" => -.28f,
                            "Left Arm Down-Up" or "Right Arm Down-Up" => -.17f,
                            "Left Arm Front-Back" => -.22f,
                            "Right Arm Front-Back" => .04f,
                            "Head Nod Down-Up" or "Neck Nod Down-Up" => -.12f,
                            _ => 0f
                        };
                        value += offset * reach;
                        keys[f] = new Keyframe(f/result.frameRate, value);
                    }
                    var curve = new AnimationCurve(keys);
                    for (int f = 0; f < keys.Length; f++) curve.SmoothTangents(f, 0);
                    curves[i] = curve;
                }
                AnimationUtility.SetEditorCurves(result, bindings, curves);
                var settings = AnimationUtility.GetAnimationClipSettings(source);
                settings.startTime = 0;
                settings.stopTime = frames/result.frameRate;
                settings.loopTime = loop;
                settings.loopBlend = loop;
                AnimationUtility.SetAnimationClipSettings(result, settings);
                EditorUtility.SetDirty(result);
                controller[original.animationClips.Single(c => c.name == state)] = result;
            }
        }
    }
}

