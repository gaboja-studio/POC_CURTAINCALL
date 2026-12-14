using System.Reflection;
using NUnit.Framework;
using UnityEngine;

namespace CurtainCall.WaitingRoom.EditorTools
{
    public class PerformancePropPickupTests
    {
        [Test]
        public void DiagonalDoesNotReachEmptyCorner()
        {
            var bounds = new Bounds(Vector3.zero, new Vector3(3.72f, 3.72f, .5f));
            var at = new Vector3(1, 1, 0).normalized * 3.6f;
            var method = typeof(PerformancePropPickup).GetMethod("DiscPoint", BindingFlags.NonPublic | BindingFlags.Static);
            var near = (Vector3)method.Invoke(null, new object[] { bounds, at });
            Assert.That(Vector3.Distance(near, at), Is.EqualTo(1.74f).Within(.001f));
        }

        [Test]
        public void ExtraPropIsNotInDiscovery()
        {
            var root = new GameObject();
            var extra = new GameObject();
            try
            {
                var set = root.AddComponent<PerformancePropDiscovery>();
                set.Configure("HumanCannon", "Test", new[] { root }, null);
                Assert.IsTrue(set.Includes(root));
                Assert.IsFalse(set.Includes(extra));
            }
            finally
            {
                Object.DestroyImmediate(root);
                Object.DestroyImmediate(extra);
            }
        }
    }
}
