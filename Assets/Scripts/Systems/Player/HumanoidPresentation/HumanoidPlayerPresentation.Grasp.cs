using System;
using System.Collections.Generic;
using CurtainCall.CharacterArt;
using CurtainCall.Settings;
using CurtainCall.Tightrope;
using UnityEngine;

namespace CurtainCall.Player
{
    // A grip band, the bare bar and the valleys between braided strands have different radii.
    // Intersect the outward ray with the displayed mesh in its local frame. The parameter of
    // the inverse-transformed (unnormalized) ray is still a world distance in metres.
    sealed class HangGripProfile
    {
        const int BinCount = 64;
        static readonly Dictionary<(Mesh, int), HangGripProfile> profiles = new();
        readonly List<int>[] bins = new List<int>[BinCount];
        readonly Vector3[] vertices;
        readonly int[] triangles;
        readonly int along;
        readonly float begin, scale;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reset() => profiles.Clear();

        HangGripProfile(Mesh mesh, int along)
        {
            this.along = along;
            vertices = mesh.vertices;
            triangles = mesh.triangles;
            begin = mesh.bounds.min[along];
            scale = BinCount / Mathf.Max(.000001f, mesh.bounds.size[along]);
            for (int i = 0; i < bins.Length; i++) bins[i] = new List<int>();
            for (int i = 0; i < triangles.Length; i += 3)
            {
                int a = Bin(vertices[triangles[i]]), b = Bin(vertices[triangles[i+1]]), c = Bin(vertices[triangles[i+2]]);
                int end = Mathf.Max(a, Mathf.Max(b, c));
                for (int k = Mathf.Min(a, Mathf.Min(b, c)); k <= end; k++) bins[k].Add(i);
            }
        }

        int Bin(Vector3 p) => Mathf.Clamp(Mathf.FloorToInt((p[along] - begin) * scale), 0, BinCount-1);

        static HangGripProfile Get(MeshFilter filter, Vector3 axis)
        {
            var localAxis = filter.transform.InverseTransformVector(axis);
            int along = Mathf.Abs(localAxis.x) > Mathf.Abs(localAxis.y) ? 0 : 1;
            if (Mathf.Abs(localAxis.z) > Mathf.Abs(localAxis[along])) along = 2;
            var key = (filter.sharedMesh, along);
            if (!profiles.TryGetValue(key, out var profile)) profiles[key] = profile = new HangGripProfile(key.Item1, along);
            return profile;
        }

        // A thumb can rest in the valley between strands. Measure against the nearest
        // triangle (including edges), in world metres even on stretched rope modules.
        public struct Face
        {
            Vector3 a, b, c, normal;
            public Bounds bounds;

            public Face(Vector3 a, Vector3 b, Vector3 c)
            {
                this.a = a; this.b = b; this.c = c;
                var cross = Vector3.Cross(b-a, c-a);
                normal = cross / Mathf.Max(1e-16f, cross.magnitude);
                bounds = new Bounds(a, Vector3.zero);
                bounds.Encapsulate(b);
                bounds.Encapsulate(c);
            }

            static float Edge(Vector3 p, Vector3 from, Vector3 to)
            {
                var edge = to-from;
                float t = Mathf.Clamp01(Vector3.Dot(p-from, edge) / Mathf.Max(1e-16f, edge.sqrMagnitude));
                return (p-from-t*edge).sqrMagnitude;
            }

            public void Measure(Vector3 p, ref float nearest, ref bool inside)
            {
                if (bounds.SqrDistance(p) >= nearest || normal.sqrMagnitude < .5f) return;
                float h = Vector3.Dot(normal, p-a);
                if (h*h >= nearest) return;
                float sq = h*h;
                if (Vector3.Dot(Vector3.Cross(b-a, p-a), normal) < 0f ||
                    Vector3.Dot(Vector3.Cross(c-b, p-b), normal) < 0f ||
                    Vector3.Dot(Vector3.Cross(a-c, p-c), normal) < 0f)
                    sq = Mathf.Min(Edge(p,a,b), Mathf.Min(Edge(p,b,c), Edge(p,c,a)));
                if (sq >= nearest) return;
                nearest = sq;
                inside = h < 0f;
            }
        }

        public static void NearbyFaces(HangGripGeometry shape, Vector3 center, float reach, List<Face> faces)
        {
            faces.Clear();
            var filter = shape.RendererMesh;
            if (!filter || !filter.sharedMesh || !filter.sharedMesh.isReadable) return;
            var profile = Get(filter, shape.Axis);
            var world = filter.transform.localToWorldMatrix;
            for (int i = 0; i < profile.triangles.Length; i += 3)
            {
                var f = new Face(world.MultiplyPoint3x4(profile.vertices[profile.triangles[i]]),
                                 world.MultiplyPoint3x4(profile.vertices[profile.triangles[i+1]]),
                                 world.MultiplyPoint3x4(profile.vertices[profile.triangles[i+2]]));
                if (f.bounds.SqrDistance(center) <= reach*reach) faces.Add(f);
            }
        }

        public static float Radius(HangGripGeometry shape, Vector3 station, Vector3 outward)
        {
            float hit = SurfaceHeight(shape, shape.Nearest(station), outward);
            return hit > 0f ? hit : shape.Radius;
        }

        // Intersect a line parallel to the palm's approach, at this skin vertex's own
        // axial station and tangential height. Empty space between strands is significant.
        public static float SurfaceHeight(HangGripGeometry shape, Vector3 point, Vector3 outward)
        {
            var normal = Vector3.ProjectOnPlane(outward, shape.Axis).normalized;
            var relative = point - shape.Nearest(point);
            var origin = point - normal * Vector3.Dot(relative, normal);
            var filter = shape.RendererMesh;
            if (!filter || !filter.sharedMesh || !filter.sharedMesh.isReadable)
            {
                float heightSquared = shape.Radius * shape.Radius - (origin - shape.Nearest(origin)).sqrMagnitude;
                return heightSquared >= 0f ? Mathf.Sqrt(heightSquared) : -1f;
            }
            var t = filter.transform;
            return Get(filter, shape.Axis).OuterHit(t.InverseTransformPoint(origin), t.InverseTransformVector(normal));
        }

        float OuterHit(Vector3 origin, Vector3 ray)
        {
            float result = -1f;
            foreach (int i in bins[Bin(origin)])
            {
                var a = vertices[triangles[i]];
                var ab = vertices[triangles[i+1]] - a;
                var ac = vertices[triangles[i+2]] - a;
                var h = Vector3.Cross(ray, ac);
                float determinant = Vector3.Dot(ab, h);
                if (Mathf.Abs(determinant) < 1e-10f) continue;
                var s = origin - a;
                float u = Vector3.Dot(s, h) / determinant;
                if (u < 0f || u > 1f) continue;
                var q = Vector3.Cross(s, ab);
                float v = Vector3.Dot(ray, q) / determinant;
                if (v >= 0f && u + v <= 1f) result = Mathf.Max(result, Vector3.Dot(ac, q) / determinant);
            }
            return result;
        }
    }

    public sealed partial class HumanoidPlayerPresentation
    {
        TightropeCourse geometryCourse;
        int geometryLane;
        float geometryDistance;
        PerformerFingerRig fingerRig;
        PerformerWardrobe gripWardrobe;
        MountedHand leftGrasp, rightGrasp;
        readonly HandAttachment leftAttachment = new(), rightAttachment = new();
        HangGripGeometry leftSurface, rightSurface;
        Vector3 leftCenter, rightCenter;
        float leftRadius, rightRadius;
        bool leftGripVisible, rightGripVisible;

        // Hand stations are measured in the course's lane coordinate. The shoulder
        // supplies an anatomical offset once on entry, never the position of a planted glove.
        const float CrawlStance = .64f;
        int ropeCrawlState;
        TightropeCourse crawlCourse;
        int crawlLane;
        BodyPart crawlLoss;
        float crawlOrigin, crawlFacing, crawlStride, shoulderStation, lastCrawlDistance, crawlMoving;
        float lastCrawlTravelTime;
        bool crawlTravelling;

        sealed class CrawlHand
        {
            public MountedHand glove;
            public readonly HandAttachment attachment = new();
            public bool wrapped, planted, parkAhead;
            public Vector3 site, palm, pole;
            public HangGripGeometry segment;
            public BoundingSphere reach;
        }
        readonly CrawlHand crawlLeft = new(), crawlRight = new();

        void ApplyRopeCrawl(TightropeCourse course, int lane, float distance, Vector3 laneForward,
            HangGripGeometry rope, Vector3 center, bool moving)
        {
            var a = model.Animator;
            if (!a.isActiveAndEnabled || !fingerRig || fingerRig.joints.Length != 30 ||
                !gripWardrobe || gripWardrobe.segments?.Length != 4) { crawlCourse = null; return; }
            for (int layer = 1; layer < a.layerCount; layer++)
                if (a.GetLayerWeight(layer) > 0f) { crawlCourse = null; return; }
            // A rescue, impact or item clip can still be fading out of the base layer.
            var state = a.GetCurrentAnimatorStateInfo(0);
            if (state.shortNameHash != ropeCrawlState ||
                a.IsInTransition(0) && a.GetNextAnimatorStateInfo(0).shortNameHash != ropeCrawlState)
            { crawlCourse = null; return; }

            var loss = model.LostParts;
            bool left = (loss & BodyPart.LeftArm) == 0, right = (loss & BodyPart.RightArm) == 0;
            bool single = !left || !right;
            var shoulder = a.GetBoneTransform(left ? HumanBodyBones.LeftUpperArm : HumanBodyBones.RightUpperArm);
            var elbow = a.GetBoneTransform(left ? HumanBodyBones.LeftLowerArm : HumanBodyBones.RightLowerArm);
            var wrist = a.GetBoneTransform(left ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand);
            float length = Vector3.Distance(shoulder.position, elbow.position) + Vector3.Distance(elbow.position, wrist.position);
            var shoulders = single ? shoulder.position : (shoulder.position + a.GetBoneTransform(HumanBodyBones.RightUpperArm).position) * .5f;
            float facing = Vector3.Dot(transform.forward, laneForward) < 0f ? -1f : 1f;
            if (crawlCourse != course || crawlLane != lane || crawlLoss != loss || crawlFacing != facing ||
                Mathf.Abs(distance - lastCrawlDistance) > crawlStride)
            {
                crawlCourse = course;
                crawlLane = lane;
                crawlLoss = loss;
                crawlFacing = facing;
                crawlOrigin = lastCrawlDistance = distance;
                // At the course travel speed even the shortest performer needs time
                // to take weight before releasing. The reach solve accommodates the stroke.
                crawlStride = Mathf.Max(.64f, 1.10f * length) / Settings.GameSettings.Base.Presentation.RopeMotionTempo;
                shoulderStation = Vector3.Dot(shoulders - transform.position, laneForward);
                crawlMoving = moving ? 1f : 0f;
                crawlTravelling = true;
                lastCrawlTravelTime = Time.time;
                crawlLeft.attachment.Release();
                crawlRight.attachment.Release();
            }
            if (Mathf.Abs(distance - lastCrawlDistance) > .00001f) lastCrawlTravelTime = Time.time;
            lastCrawlDistance = distance;
            bool travelling = moving && Time.time - lastCrawlTravelTime < .12f;
            crawlMoving = Mathf.MoveTowards(crawlMoving, travelling ? 1f : 0f, Time.deltaTime * 8f);
            float cycle = (distance - crawlOrigin) * facing / crawlStride;
            float beats = single ? 1f : 2f;
            float beat = Mathf.Repeat(cycle * beats, 1f);
            float pull = Mathf.InverseLerp(.04f, single ? CrawlStance : .94f, beat);
            // Redistribute one interval of visual travel into the loaded stroke.
            // In the one-arm recovery the shoulder stays behind while the hand advances.
            float haul = (Mathf.SmoothStep(0f, 1f, pull) - beat) * crawlStride / beats * crawlMoving;
            Vector3 along = rope.Axis * facing;
            Vector3 up = Vector3.ProjectOnPlane(Vector3.up, along).normalized;
            Vector3 outside = Vector3.Cross(up, along);
            float sideLoad = single ? (left ? -.24f : .24f) : -.07f * Mathf.Sin(2f * Mathf.PI * cycle) * crawlMoving;
            float height = rope.RadiusAt(center, up) + length * (.59f + .06f * Mathf.Sin(Mathf.PI * pull) * crawlMoving);
            var visual = model.transform;
            Vector3 before = visual.localPosition;
            visual.position += center + along * (shoulderStation * facing + haul) + up * height + outside * (sideLoad * length) - shoulders;

            if (left) Plan(crawlLeft, true, 0f);
            if (right) Plan(crawlRight, false, single ? 0f : .5f);
            crawlTravelling = travelling;
            // A broad costume or a sagging module can exhaust an arm's reach.
            // Put the visual shoulders inside both reach spheres before bending either elbow.
            Vector3 shift = Vector3.zero;
            if (single)
            {
                // End the loaded pull before the shoulder travels so far past the
                // planted wrist that the hand has to fold backwards.
                var reach = left ? crawlLeft.reach : crawlRight.reach;
                float trailing = Vector3.Dot(reach.position, along);
                shift = along * Mathf.Min(0f, trailing + .18f * length);
            }
            for (int i = 0; i < 4; i++)
            {
                Vector3 previous = shift;
                if (left) shift = WithinReach(shift, crawlLeft.reach);
                if (right) shift = WithinReach(shift, crawlRight.reach);
                if ((shift - previous).sqrMagnitude < 1e-10f) break;
            }
            visual.position += shift;
            alignedModel = visual;
            alignmentOffset = visual.localPosition - before;
            if (left) Seat(crawlLeft, true);
            if (right) Seat(crawlRight, false);

            void Plan(CrawlHand hand, bool isLeft, float offset)
            {
                float stroke = cycle + offset;
                float phase = Mathf.Repeat(stroke, 1f);
                float swing = Mathf.InverseLerp(CrawlStance, 1f, phase);
                // Choose the nearer station once at the stop. Both park curves meet
                // the stroke endpoints continuously even if travel resumes in reverse.
                if (crawlTravelling && !travelling) hand.parkAhead = swing >= .5f;
                float parkedSwing = Mathf.Clamp01(2f * swing - (hand.parkAhead ? 0f : 1f));
                float advance = Mathf.SmoothStep(0f, 1f, Mathf.Lerp(parkedSwing, swing, crawlMoving));
                float station = crawlOrigin + shoulderStation +
                    (Mathf.Floor(stroke) - offset + (single ? .5f : .39f) + advance) * crawlStride * facing;
                if (!course.TryGetGripGeometry(lane, station, out hand.segment, out hand.site))
                {
                    // Reach up to an end or a cut in the visible rope.
                    var query = course.GetLanePosition(lane, station);
                    if (!course.TryGetHangTarget(lane, query, out float edge, out _) ||
                        !course.TryGetGripGeometry(lane, edge, out hand.segment, out hand.site))
                    { hand.segment = rope; hand.site = rope.Nearest(query); }
                }
                var shape = hand.segment;
                var tangent = shape.Axis * facing;
                var crest = Vector3.ProjectOnPlane(Vector3.up, tangent).normalized;
                var side = Vector3.Cross(crest, tangent) * (isLeft ? -1f : 1f);
                // Heel on the near side of the crest, fingertips across the braid.
                var outward = (crest + side * .10f).normalized;
                var skin = gripWardrobe.segments[isLeft ? 2 : 3];
                if (hand.glove == null || hand.glove.Mesh != skin.sharedMesh)
                {
                    hand.glove = new MountedHand(fingerRig.joints, isLeft ? 0 : 15, skin);
                    hand.attachment.Release();
                    hand.wrapped = false;
                }
                var gloveWrist = a.GetBoneTransform(isLeft ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand);
                float arc = Mathf.Sin(Mathf.PI * swing) * crawlMoving;
                hand.planted = swing == 0f || crawlMoving == 0f;
                if (!hand.planted || !hand.attachment.Restore(shape, hand.site, gloveWrist, out hand.palm, out _))
                {
                    float radius = shape.RadiusAt(hand.site, outward);
                    hand.palm = hand.glove.Place(a, isLeft, hand.site, shape, outward, radius, true, tangent);
                    if (hand.planted) hand.attachment.Attach(shape, hand.site, hand.palm, outward, gloveWrist);
                    else hand.attachment.Release();
                }
                if (hand.wrapped)
                    hand.glove.RestoreFingers(1f - Mathf.SmoothStep(0f, 1f, Mathf.Min(1f, arc * 2f)));
                hand.palm += (crest * .20f + side * .12f) * (length * arc);
                hand.pole = -tangent + side * (.55f + .55f * arc) + crest * (.15f + .45f * arc);
                hand.reach = ArmReach(a, isLeft, gloveWrist, hand.palm);
            }

            void Seat(CrawlHand hand, bool isLeft)
            {
                AlignArmToContact(a, isLeft, hand.palm, hand.pole);
                hand.glove.AlignSleeveRoll();
                if (hand.planted && !hand.attachment.Reused)
                {
                    // Replanting runs for every visible performer on every peer. The regular
                    // joint wrap is enough here. Reserve the full skin/mesh fit for hanging.
                    bool onStage = course.gameObject.scene.name == GameSettings.Base.SpaceTransition.TightropeScene;
                    hand.glove.Close(hand.segment, hand.site, refineThumb: !onStage);
                    hand.wrapped = true;
                }
            }
        }

        static Vector3 WithinReach(Vector3 shift, BoundingSphere reach) =>
            reach.position + Vector3.ClampMagnitude(shift - reach.position, reach.radius * .97f);

        bool ReadRope(TightropeCourse course, int lane, float distance, out Vector3 grip)
        {
            geometryCourse = course;
            geometryLane = lane;
            geometryDistance = distance;
            return course.TryGetGripGeometry(lane, distance, out surface, out grip);
        }

        /// <summary>Read after LateUpdate. The center is on the visible centerline at this hand's station.</summary>
        public bool TryGetHangContact(bool left, out Vector3 center, out Vector3 axis, out float radius)
        {
            var shape = left ? leftSurface : rightSurface;
            center = left ? leftCenter : rightCenter;
            axis = shape.Axis;
            radius = left ? leftRadius : rightRadius;
            return left ? leftGripVisible : rightGripVisible;
        }

        /// <summary>The displayed support mesh for independent skin-to-triangle measurements.</summary>
        public MeshFilter GetHangContactMesh(bool left) => (left ? leftGripVisible : rightGripVisible)
            ? (left ? leftSurface : rightSurface).RendererMesh : null;

        // The grip travels with the rendered module, including its roll about the shaft.
        // A change of axial station (sliding along a rope) acquires a new surface contact.
        sealed class HandAttachment
        {
            MeshFilter module;
            Mesh mesh;
            Vector3 localStation, localPalm, localApproach;
            Quaternion localWrist;
            public bool Reused { get; private set; }

            public void Release() { module = null; mesh = null; Reused = false; }

            public bool Restore(HangGripGeometry shape, Vector3 site, Transform wrist, out Vector3 palm, out Vector3 outward)
            {
                palm = outward = default;
                Reused = module && module == shape.RendererMesh && module.sharedMesh == mesh &&
                    (module.transform.TransformPoint(localStation) - site).sqrMagnitude < 1e-8f;
                if (!Reused) return false;
                var frame = module.transform;
                wrist.rotation = frame.rotation * localWrist;
                outward = frame.TransformDirection(localApproach);
                palm = frame.TransformPoint(localPalm);
                return true;
            }

            public void Attach(HangGripGeometry shape, Vector3 site, Vector3 palm, Vector3 outward, Transform wrist)
            {
                module = shape.RendererMesh;
                if (!module) return;
                mesh = module.sharedMesh;
                var frame = module.transform;
                localStation = frame.InverseTransformPoint(site);
                localPalm = frame.InverseTransformPoint(palm);
                localApproach = frame.InverseTransformDirection(outward);
                localWrist = Quaternion.Inverse(frame.rotation) * wrist.rotation;
            }
        }

        Vector3 PrepareGrasp(bool left, bool onRope, ref MountedHand hand, ref Vector3 site)
        {
            var shape = surface;
            float along = Vector3.Dot(site - shape.Start, shape.Axis);
            if (geometryCourse && (along < 0 || along > Vector3.Distance(shape.Start, shape.End)))
            {
                // Adjacent modules can have a different heading on a sagging wire.
                float delta = Vector3.Dot(site - geometryCourse.GetLanePosition(geometryLane, geometryDistance), shape.Axis);
                if (geometryCourse.TryGetGripGeometry(geometryLane, geometryDistance + delta, out var neighbour, out var next))
                { shape = neighbour; site = next; }
            }
            site = shape.Nearest(site);
            if (left) { leftSurface = shape; leftCenter = site; }
            else { rightSurface = shape; rightCenter = site; }
            var attachment = left ? leftAttachment : rightAttachment;
            var wrist = model.Animator.GetBoneTransform(left ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand);
            if (fingerRig && fingerRig.joints.Length == 30)
            {
                var skin = gripWardrobe && gripWardrobe.segments?.Length == 4 ? gripWardrobe.segments[left ? 2 : 3] : model.Original;
                if (hand == null || hand.Mesh != skin.sharedMesh)
                {
                    attachment.Release();
                    hand = new MountedHand(fingerRig.joints, left ? 0 : 15, skin);
                }
            }
            if (attachment.Restore(shape, site, wrist, out var palm, out var normal))
            {
                hand?.RestoreFingers();
                float heldRadius = shape.RadiusAt(site, normal);
                if (left) leftRadius = heldRadius; else rightRadius = heldRadius;
                return palm;
            }
            // The wrist arrives from below the apparatus. Seat the heel on the lower flank
            // so the fingers can wrap up and the thumb can oppose them underneath.
            var outward = Vector3.ProjectOnPlane(-model.transform.forward - Vector3.up * .65f, shape.Axis).normalized;
            if (outward.sqrMagnitude < .01f) outward = Vector3.Cross(shape.Axis, Vector3.up).normalized;
            float radius = shape.RadiusAt(site, outward);
            if (hand != null && !onRope)
            {
                outward = hand.OverhandNormal(shape.Axis, model.transform.forward, radius);
                radius = shape.RadiusAt(site, outward);
            }
            if (left) leftRadius = radius; else rightRadius = radius;
            palm = hand == null ? site + outward * radius : hand.Place(model.Animator, left, site, shape, outward, radius, onRope);
            attachment.Attach(shape, site, palm, outward, wrist);
            return palm;
        }

        // Refine the saddle and flexion of this thumb only when its posed glove intersects
        // the braid. Skinning uses the actual arm segment and its weighted bind vertices.
        sealed class RopeThumb
        {
            readonly SkinnedMeshRenderer skin;
            readonly Transform[] bones;
            readonly Matrix4x4[] bind, palette;
            readonly int[] moving;
            readonly List<(Vector3 rest, BoneWeight weights)> vertices = new();
            readonly List<HangGripProfile.Face> faces = new();
            readonly float[] depths;

            public RopeThumb(SkinnedMeshRenderer skin, Transform[] bones, Matrix4x4[] bind,
                             Vector3[] rest, BoneWeight[] weights, Transform thumb)
            {
                this.skin = skin;
                this.bones = bones;
                this.bind = bind;
                palette = new Matrix4x4[bind.Length];
                var thumbBones = new List<int>();
                for (int i = 0; i < bones.Length; i++)
                    if (bones[i] && bones[i].IsChildOf(thumb)) thumbBones.Add(i);
                moving = thumbBones.ToArray();
                for (int i = 0; i < weights.Length; i++)
                    if (thumbBones.Contains(weights[i].boneIndex0)) vertices.Add((rest[i], weights[i]));
                depths = new float[vertices.Count];
            }

            (float depth, float gap) Measure(int stride)
            {
                foreach (int i in moving) palette[i] = bones[i].localToWorldMatrix * bind[i];
                float closest = float.PositiveInfinity;
                int count = 0;
                for (int i = 0; i < vertices.Count; i += stride)
                {
                    var (v, w) = vertices[i];
                    var p = palette[w.boneIndex0].MultiplyPoint3x4(v) * w.weight0;
                    if (w.weight1 > 0) p += palette[w.boneIndex1].MultiplyPoint3x4(v) * w.weight1;
                    if (w.weight2 > 0) p += palette[w.boneIndex2].MultiplyPoint3x4(v) * w.weight2;
                    if (w.weight3 > 0) p += palette[w.boneIndex3].MultiplyPoint3x4(v) * w.weight3;
                    float nearest = float.PositiveInfinity;
                    bool inside = false;
                    foreach (var face in faces) face.Measure(p, ref nearest, ref inside);
                    closest = Mathf.Min(closest, nearest);
                    depths[count++] = inside ? nearest : 0f;
                }
                Array.Sort(depths, 0, count);
                return (Mathf.Sqrt(depths[(count-1)*95/100]), Mathf.Sqrt(closest));
            }

            public void Fit(HangGripGeometry shape, PerformerFingerRig.Joint[] joints, int start,
                            Vector3 link, Quaternion saddle, Vector3 flex)
            {
                if (!skin || !skin.enabled || skin.forceRenderingOff || !skin.gameObject.activeInHierarchy || vertices.Count == 0) return;
                var root = joints[start];
                var tip = joints[start+2].bone;
                float reach = Vector3.Distance(root.bone.position, joints[start+1].bone.position)
                            + Vector3.Distance(joints[start+1].bone.position, tip.position)
                            + tip.TransformVector(joints[start+2].bindPosition).magnitude + 2f * shape.Radius;
                HangGripProfile.NearbyFaces(shape, root.bone.position, reach, faces);
                if (faces.Count == 0) return;
                for (int i = 0; i < palette.Length; i++)
                    if (bones[i]) palette[i] = bones[i].localToWorldMatrix * bind[i];
                var initial = Measure(1);
                if (initial.depth <= .004f) return;

                var opposition = Quaternion.Inverse(root.open) * saddle;
                var spreadAxis = Vector3.Cross(root.axis, link).normalized;
                void Pose(float oppose, float spread, Vector3 curl)
                {
                    var swing = Quaternion.AngleAxis(spread, spreadAxis) * Quaternion.SlerpUnclamped(Quaternion.identity, opposition, oppose);
                    root.bone.localRotation = root.open * Quaternion.RotateTowards(Quaternion.identity, swing, 45f)
                                            * Quaternion.AngleAxis(curl.x, root.axis);
                    for (int k = 1; k < 3; k++)
                    {
                        var joint = joints[start+k];
                        joint.bone.localRotation = joint.open * Quaternion.AngleAxis(curl[k], joint.axis);
                    }
                }
                // Bias toward the acquired opposition and keep a thumb pad within contact
                // distance. Use a bounded vertex sample to rank poses, then check the winner
                // against every thumb vertex before retaining it.
                float Cost((float depth, float gap) m) =>
                    Mathf.Max(0f, m.depth-.0025f) + 3f * Mathf.Max(0f, m.gap-.003f);
                int stride = Mathf.Max(1, Mathf.CeilToInt(vertices.Count / 128f));
                float bestCost = Cost(Measure(stride));
                var best = (oppose: 1f, spread: 0f, curl: flex);
                void Try(float oppose, float spread, Vector3 curl)
                {
                    for (int k = 0; k < 3; k++) curl[k] = Mathf.Clamp(curl[k], 0f, joints[start+k].limit);
                    Pose(oppose, spread, curl);
                    float change = Mathf.Abs(spread) + Mathf.Abs(oppose-1f)*Quaternion.Angle(Quaternion.identity, opposition)
                                 + (curl-flex).magnitude;
                    float cost = Cost(Measure(stride)) + .000004f * change;
                    if (cost < bestCost) { bestCost = cost; best = (oppose, spread, curl); }
                }
                for (int spread = -30; spread <= 30; spread += 15)
                    for (int o = 0; o <= 2; o++)
                    {
                        Try(.5f*o, spread, flex);
                        Try(.5f*o, spread, flex*.5f);
                    }
                for (float step = 8f; step >= 2f; step *= .5f)
                {
                    var seed = best;
                    Try(seed.oppose, seed.spread-step, seed.curl);
                    Try(seed.oppose, seed.spread+step, seed.curl);
                    for (int k = 0; k < 3; k++)
                    {
                        seed = best;
                        var curl = seed.curl;
                        curl[k] -= step;
                        Try(seed.oppose, seed.spread, curl);
                        curl[k] += 2f * step;
                        Try(seed.oppose, seed.spread, curl);
                    }
                }
                Pose(best.oppose, best.spread, best.curl);
                var final = Measure(1);
                if (final.depth >= initial.depth || final.gap > Mathf.Max(.006f, initial.gap) || Cost(final) >= Cost(initial))
                    Pose(1f, 0f, flex);
            }
        }

        sealed class MountedHand
        {
            const float RopeGloveClearance = .002f; // World metres between the fitted glove and faceted braid.
            Vector3 gloveOffset;
            readonly RopeThumb ropeThumb;
            readonly PerformerFingerRig.Joint[] joints;
            readonly int start;
            // Vectors in each phalanx's bind frame. Scale is applied only when solving in world space.
            readonly Vector3[] ends = new Vector3[15], pads = new Vector3[15];
            readonly List<Vector3> palmSkin = new();
            readonly Pose[] heldFingers = new Pose[15];
            readonly Transform wrist, forearm;
            readonly Quaternion forearmBind;
            readonly Vector3 forearmAxis;
            readonly float[] profileRadii = new float[48];
            readonly Vector3[] openLinks = new Vector3[3], hingeAxes = new Vector3[3];
            readonly float[] padDepths = new float[3];
            public readonly Mesh Mesh;

            public MountedHand(PerformerFingerRig.Joint[] joints, int start, SkinnedMeshRenderer skin)
            {
                this.joints = joints;
                this.start = start;
                Mesh = skin.sharedMesh;
                var bones = skin.bones;
                var map = new int[bones.Length];
                Array.Fill(map, -1);
                for (int i = 0; i < 15; i++)
                {
                    var joint = joints[start + i];
                    ends[i] = i % 3 < 2 ? joints[start + i + 1].bindPosition
                        : Quaternion.Inverse(joint.open) * joint.bindPosition;
                    int index = Array.IndexOf(bones, joint.bone);
                    if (index >= 0) map[index] = i;
                }
                var thickness = new float[15];
                var tips = new float[15];
                if (Mesh && Mesh.isReadable)
                {
                    var vertices = Mesh.vertices;
                    var weights = Mesh.boneWeights;
                    var bind = Mesh.bindposes;
                    ropeThumb = new RopeThumb(skin, bones, bind, vertices, weights, joints[start].bone);
                    wrist = joints[start + 6].bone.parent;
                    forearm = wrist.parent;
                    int wristIndex = Array.IndexOf(bones, wrist);
                    int lowerIndex = Array.IndexOf(bones, forearm);
                    int upperIndex = Array.IndexOf(bones, forearm.parent);
                    if (upperIndex >= 0 && lowerIndex >= 0 && wristIndex >= 0)
                    {
                        forearmBind = (bind[upperIndex] * bind[lowerIndex].inverse).rotation;
                        forearmAxis = (bind[lowerIndex] * bind[wristIndex].inverse).MultiplyPoint3x4(Vector3.zero).normalized;
                    }
                    var longitudinal = joints[start + 6].bindPosition;
                    var width = joints[start + 3].bindPosition - joints[start + 12].bindPosition;
                    var palmarNormal = joints[start + 6].open * Vector3.Cross(joints[start + 6].axis, ends[6]).normalized;
                    var palmCells = new Dictionary<int, Vector3>();
                    for (int v = 0; v < weights.Length; v++)
                    {
                        int index = weights[v].boneIndex0;
                        if (index == wristIndex && weights[v].weight0 >= .75f)
                        {
                            var vertex = bind[index].MultiplyPoint3x4(vertices[v]);
                            float along = Vector3.Dot(vertex, longitudinal) / longitudinal.sqrMagnitude;
                            float across = Vector3.Dot(vertex - longitudinal, width) / width.sqrMagnitude;
                            if (along >= .25f && along <= 1.05f && Mathf.Abs(across) <= .65f)
                            {
                                int cell = Mathf.FloorToInt(along * 8) * 16 + Mathf.FloorToInt((across + .65f) * 8);
                                if (!palmCells.TryGetValue(cell, out var old) || Vector3.Dot(vertex - old, palmarNormal) > 0)
                                    palmCells[cell] = vertex;
                            }
                        }
                        int i = map[index];
                        if (i < 0 || weights[v].weight0 < .5f) continue;
                        var p = bind[index].MultiplyPoint3x4(vertices[v]);
                        var direction = ends[i].normalized;
                        var palmar = Vector3.Cross(joints[start + i].axis, direction).normalized;
                        float reach = Vector3.Dot(p, direction);
                        if (reach < 0f) continue;
                        tips[i] = Mathf.Max(tips[i], reach);
                        thickness[i] = Mathf.Max(thickness[i], Vector3.Dot(p, palmar));
                    }
                    palmSkin.AddRange(palmCells.Values);
                }
                for (int i = 0; i < 15; i++)
                {
                    var direction = ends[i].normalized;
                    float pad = thickness[i] > 0 ? thickness[i] : ends[i].magnitude * .22f;
                    pads[i] = Vector3.Cross(joints[start + i].axis, direction).normalized * pad;
                    if (i % 3 == 2 && tips[i] > pad) ends[i] = direction * (tips[i] - pad);
                }
            }

            // AlignArm aims the links and preserves the already seated glove. Remove
            // excess axial rotation relative to the actual sleeve bind after both aims.
            public void AlignSleeveRoll()
            {
                if (forearmAxis == Vector3.zero) return;
                Quaternion delta = Quaternion.Inverse(forearmBind) * forearm.localRotation;
                float axial = Vector3.Dot(new Vector3(delta.x, delta.y, delta.z), forearmAxis);
                float twist = Mathf.DeltaAngle(0f, 2f * Mathf.Rad2Deg * Mathf.Atan2(axial, delta.w));
                const float freeRoll = 8f;
                float unwind = Mathf.Clamp(twist, -freeRoll, freeRoll) - twist;
                if (Mathf.Abs(unwind) < .001f) return;
                var seated = wrist.rotation;
                forearm.rotation = Quaternion.AngleAxis(unwind, wrist.position - forearm.position) * forearm.rotation;
                wrist.rotation = seated;
            }

            public Vector3 OverhandNormal(Vector3 shaft, Vector3 facing, float radius)
            {
                var up = Vector3.ProjectOnPlane(Vector3.up, shaft).normalized;
                var rear = Vector3.Cross(up, shaft).normalized;
                if (Vector3.Dot(rear, facing) > 0f) rear = -rear;
                // Reserve the distal phalanx for the descending side. The first two links
                // determine how far below the crest the palm can sit on this shaft.
                float proximal = joints[start+6].bone.TransformVector(ends[6]).magnitude;
                float middle = joints[start+7].bone.TransformVector(ends[7]).magnitude;
                float pad = joints[start+6].bone.TransformVector(pads[6]).magnitude;
                float toCrest = Mathf.Min(Mathf.PI * .45f, (proximal + middle) / (radius + pad));
                return rear * Mathf.Sin(toCrest) + up * Mathf.Cos(toCrest);
            }

            public Vector3 Place(Animator animator, bool left, Vector3 site, HangGripGeometry shape,
                Vector3 outward, float radius, bool onRope, Vector3 pullAxis = default)
            {
                var middle = joints[start + 6];
                var wrist = middle.bone.parent;
                var tangent = Vector3.Cross(shape.Axis, outward).normalized;
                if (Vector3.Dot(tangent, Vector3.up) < 0f) tangent = -tangent;
                // Lead with the thumb along the rope. The four knuckles pass the
                // crown diagonally, leaving the thumb on the near side during load.
                bool pulling = pullAxis != Vector3.zero;
                if (pulling) tangent = Vector3.Slerp(tangent, pullAxis, .30f);
                var localFinger = middle.open * ends[6];
                var localInward = middle.open * Vector3.Cross(middle.axis, ends[6]);
                wrist.rotation = Quaternion.LookRotation(tangent, -outward)
                               * Quaternion.Inverse(Quaternion.LookRotation(localFinger, localInward));
                // Seat the shaft across the distal palm. Find the first contact with the
                // wrist-weighted glove surface as the hand approaches along its palmar normal.
                float pad = middle.bone.TransformVector(pads[6]).magnitude;
                float palmLength = Vector3.Distance(wrist.position, middle.bone.position);
                float fore = pulling ? Mathf.Min(radius * .82f, palmLength * .50f)
                    : Mathf.Min(radius * .55f, palmLength * .30f);
                float radial = float.NegativeInfinity;
                foreach (var vertex in palmSkin)
                {
                    var relative = wrist.TransformPoint(vertex) - middle.bone.position;
                    float surfaceHeight = HangGripProfile.SurfaceHeight(shape, site + tangent * fore + relative, outward);
                    if (surfaceHeight >= 0f)
                        radial = Mathf.Max(radial, surfaceHeight - Vector3.Dot(relative, outward));
                }
                if (!float.IsFinite(radial)) radial = radius + pad;
                gloveOffset = onRope ? outward * RopeGloveClearance : Vector3.zero;
                return site + tangent * fore + outward * radial + Palm(animator, left) - middle.bone.position + gloveOffset;
            }

            public void RestoreFingers(float closure = 1f)
            {
                for (int i = 0; i < heldFingers.Length; i++)
                {
                    var joint = joints[start+i];
                    var rotation = closure >= 1f ? heldFingers[i].rotation
                        : Quaternion.Slerp(joint.open, heldFingers[i].rotation, closure);
                    joint.bone.SetLocalPositionAndRotation(heldFingers[i].position, rotation);
                }
            }

            public void Close(HangGripGeometry shape, Vector3 site, bool refineThumb = true)
            {
                // The thumb has a saddle joint and opposes the four flexion chains.
                Quaternion saddle = Quaternion.identity;
                Vector3 thumbFlex = default;
                for (int i = 0; i < 3; i++)
                {
                    var joint = joints[start + i];
                    var bone = joint.bone;
                    // Solve the same wrap at its original contact. The whole glove carries
                    // the clearance so the finger hinges do not close back into the braid.
                    var contactPosition = bone.position - gloveOffset;
                    bone.localRotation = joint.open;
                    if (i == 0)
                    {
                        var middle = joints[start + 6].bone;
                        var thumbCenter = shape.Nearest(contactPosition);
                        var radial = (contactPosition - thumbCenter).normalized;
                        var around = Vector3.Cross(shape.Axis, radial);
                        if (Vector3.Dot(around, middle.position - bone.position) > 0f) around = -around;
                        float length = bone.TransformVector(ends[0]).magnitude
                                     + joints[start+1].bone.TransformVector(ends[1]).magnitude
                                     + joints[start+2].bone.TransformVector(ends[2]).magnitude;
                        float radius = shape.RadiusAt(thumbCenter, radial);
                        float arc = Mathf.Min(Mathf.PI * .45f, .7f * length / radius);
                        var direction = radial * Mathf.Cos(arc) + around * Mathf.Sin(arc);
                        var pad = joints[start+2].bone.TransformVector(pads[2]).magnitude;
                        var target = thumbCenter + direction * (shape.RadiusAt(thumbCenter, direction) + pad);
                        // Opposition occurs at the thumb base. Keep the two distal hinges on
                        // their authored axes and limit how far the metacarpal can swing.
                        var open = bone.rotation;
                        var opposed = Quaternion.FromToRotation(bone.TransformVector(ends[0]), target - contactPosition) * open;
                        bone.rotation = Quaternion.RotateTowards(open, opposed, 45f);
                    }
                    Quaternion rest = bone.localRotation;
                    if (i == 0) saddle = rest;
                    var axis = bone.TransformDirection(joint.axis);
                    var link = bone.TransformVector(ends[i]);
                    var origin = Vector3.ProjectOnPlane(contactPosition - site, shape.Axis);
                    var mid = contactPosition + .5f * link;
                    float clearance = shape.RadiusAt(mid, mid - shape.Nearest(mid)) + bone.TransformVector(pads[i]).magnitude;
                    float bestAngle = 0f, bestCost = float.PositiveInfinity;
                    // Each thumb hinge uses its own opposition axis. Search the actual flexion
                    // interval, keeping the whole link outside the cylinder while closing its pad.
                    void Evaluate(float angle)
                    {
                        var span = Vector3.ProjectOnPlane(Quaternion.AngleAxis(angle, axis) * link, shape.Axis);
                        float t = Mathf.Clamp01(-Vector3.Dot(origin, span) / Mathf.Max(span.sqrMagnitude, 1e-12f));
                        float penetration = Mathf.Max(0f, clearance - (origin + span * t).magnitude);
                        float padGap = Mathf.Abs((origin + span * .65f).magnitude - clearance);
                        float tipGap = Mathf.Abs((origin + span).magnitude - clearance);
                        float cost = 5f * penetration + padGap + .4f * tipGap;
                        if (cost < bestCost) { bestCost = cost; bestAngle = angle; }
                    }
                    float step = joint.limit / 8f;
                    for (int k = 0; k <= 8; k++) Evaluate(k * step);
                    float coarse = bestAngle;
                    Evaluate(Mathf.Max(0f, coarse - .5f * step));
                    Evaluate(Mathf.Min(joint.limit, coarse + .5f * step));
                    bone.localRotation = rest * Quaternion.AngleAxis(bestAngle, joint.axis);
                    thumbFlex[i] = bestAngle;
                }
                for (int first = 3; first < 15; first += 3) WrapFinger(first, shape);
                if (refineThumb && gloveOffset.sqrMagnitude > 0f)
                    ropeThumb?.Fit(shape, joints, start, ends[0], saddle, thumbFlex);
                for (int i = 0; i < 3; i++)
                {
                    var bone = joints[start+i].bone;
                    heldFingers[i] = new Pose(bone.localPosition, bone.localRotation);
                }
            }

            void WrapFinger(int first, HangGripGeometry shape)
            {
                for (int k = 0; k < 3; k++)
                {
                    var joint = joints[start + first + k];
                    joint.bone.localRotation = joint.open;
                    openLinks[k] = joint.bone.TransformVector(ends[first+k]);
                    hingeAxes[k] = joint.bone.TransformDirection(joint.axis);
                    padDepths[k] = joint.bone.TransformVector(pads[first+k]).magnitude;
                }
                var basePoint = joints[start+first].bone.position - gloveOffset;
                var axis = shape.Axis;
                var station = shape.Nearest(basePoint);
                var radial = Vector3.ProjectOnPlane(basePoint - station, axis).normalized;
                var tangent = Vector3.Cross(axis, radial);
                for (int i = 0; i < profileRadii.Length; i++)
                {
                    float a = i * (2f * Mathf.PI / profileRadii.Length);
                    profileRadii[i] = shape.RadiusAt(station, Mathf.Cos(a)*radial + Mathf.Sin(a)*tangent);
                }
                float radius = profileRadii[0];
                float HalfTurn(int k) => Mathf.Atan2(.5f * Vector3.ProjectOnPlane(openLinks[k], axis).magnitude,
                                                      radius + padDepths[k]) * Mathf.Rad2Deg;
                // Two straight links tangent to a round shaft meet at the sum of their
                // half-angles. Use the local radius and link lengths to share the closing arc.
                float pip = HalfTurn(0) + HalfTurn(1), dip = HalfTurn(1) + HalfTurn(2);
                float Gap(Vector3 p, float pad)
                {
                    float x = Vector3.Dot(p, radial), y = Vector3.Dot(p, tangent);
                    float sample = Mathf.Repeat(Mathf.Atan2(y, x) * (profileRadii.Length / (2f*Mathf.PI)), profileRadii.Length);
                    int i = Mathf.Min((int)sample, profileRadii.Length-1);
                    float r = Mathf.Lerp(profileRadii[i], profileRadii[(i+1)%profileRadii.Length], sample-i);
                    return Mathf.Sqrt(x*x + y*y) - r - pad;
                }
                var best = Vector3.zero;
                float bestCost = float.PositiveInfinity;
                void Evaluate(float mcp, float p, float d)
                {
                    p = Mathf.Min(p, joints[start+first+1].limit);
                    d = Mathf.Min(d, joints[start+first+2].limit);
                    var turn = Quaternion.identity;
                    var origin = basePoint - station;
                    float cost = .3f * Mathf.Deg2Rad * radius * (Mathf.Abs(p-pip) + Mathf.Abs(d-dip));
                    for (int k = 0; k < 3; k++)
                    {
                        turn *= Quaternion.AngleAxis(k == 0 ? mcp : k == 1 ? p : d, hingeAxes[k]);
                        var span = turn * openLinks[k];
                        float mid = Gap(origin + .5f*span, padDepths[k]);
                        origin += span;
                        float tip = Gap(origin, padDepths[k]);
                        // Distal pad contact supplies the hook. Penalize material crossing on
                        // every link, including the two links a greedy MCP solve cannot see.
                        cost += Mathf.Abs(mid) * (k == 2 ? 1.5f : .35f) + Mathf.Abs(tip) * (k == 2 ? 2f : .35f)
                              + 9f * (Mathf.Max(0f,-mid) + Mathf.Max(0f,-tip));
                    }
                    if (cost < bestCost) { bestCost = cost; best = new Vector3(mcp,p,d); }
                }
                float mcpLimit = joints[start+first].limit;
                for (int m = 0; m <= 12; m++)
                    for (int p = 1; p <= 3; p++)
                        for (int d = 1; d <= 3; d++)
                            Evaluate(mcpLimit*m/12f, pip*p*.5f, dip*d*.5f);
                var coarse = best;
                for (int m = -2; m <= 2; m++)
                    Evaluate(Mathf.Clamp(coarse.x + m * mcpLimit/48f, 0f, mcpLimit), coarse.y, coarse.z);
                for (int k = 0; k < 3; k++)
                {
                    var joint = joints[start+first+k];
                    joint.bone.localRotation = joint.open * Quaternion.AngleAxis(best[k], joint.axis);
                    heldFingers[first+k] = new Pose(joint.bone.localPosition, joint.bone.localRotation);
                }
            }
        }
    }
}
