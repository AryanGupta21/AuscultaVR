using System.Linq;
using AuscultaVR.Data;
using AuscultaVR.Editor;
using AuscultaVR.Interaction;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace AuscultaVR.Tests
{
    /// <summary>Checks the generated prefabs and project physics settings.</summary>
    public class TrainerContentTests
    {
        static T LoadPrefabComponent<T>(string path) where T : Component
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            Assert.IsNotNull(prefab, path);
            var component = prefab.GetComponentInChildren<T>(true);
            Assert.IsNotNull(component, typeof(T).Name);
            return component;
        }

        [Test]
        public void TipOnlyCollidesWithZones()
        {
            int tip = LayerMask.NameToLayer(TrainerContentBuilder.TipLayer);
            int zone = LayerMask.NameToLayer(TrainerContentBuilder.ZoneLayer);
            int body = LayerMask.NameToLayer(TrainerContentBuilder.BodyLayer);
            Assert.GreaterOrEqual(tip, 0);
            Assert.IsFalse(Physics.GetIgnoreLayerCollision(tip, zone));
            Assert.IsTrue(Physics.GetIgnoreLayerCollision(tip, body));
            Assert.IsTrue(Physics.GetIgnoreLayerCollision(tip, 0));
            Assert.IsTrue(Physics.GetIgnoreLayerCollision(tip, tip));
            Assert.IsTrue(Physics.GetIgnoreLayerCollision(zone, 0));
        }

        [Test]
        public void EveryZoneAssetHasOneTriggerOnThePatient()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Prefabs/Patient.prefab");
            Assert.IsNotNull(prefab);
            var triggers = prefab.GetComponentsInChildren<ZoneTrigger>(true);
            var assets = AssetDatabase.FindAssets("t:AuscultationZoneSO", new[] { "Assets/_Project" })
                .Select(g => AssetDatabase.LoadAssetAtPath<AuscultationZoneSO>(AssetDatabase.GUIDToAssetPath(g))).ToList();

            Assert.AreEqual(7, assets.Count);
            CollectionAssert.AreEquivalent(assets, triggers.Select(t => t.Zone));
            int layer = LayerMask.NameToLayer(TrainerContentBuilder.ZoneLayer);
            foreach (var trigger in triggers)
            {
                Assert.AreEqual(layer, trigger.gameObject.layer, trigger.name);
                Assert.IsTrue(trigger.GetComponent<Collider>().isTrigger, trigger.name);
            }
        }

        [Test]
        public void ZonesDoNotOverlap()
        {
            var triggers = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Prefabs/Patient.prefab")
                .GetComponentsInChildren<ZoneTrigger>(true);
            for (int i = 0; i < triggers.Length; i++)
            {
                for (int j = i + 1; j < triggers.Length; j++)
                {
                    float reach = triggers[i].GetComponent<SphereCollider>().radius + triggers[j].GetComponent<SphereCollider>().radius;
                    Assert.Greater(Vector3.Distance(triggers[i].transform.position, triggers[j].transform.position), reach,
                        $"{triggers[i].name} and {triggers[j].name}");
                }
            }
        }

        [Test]
        public void TipIsASeparateKinematicTriggerChild()
        {
            var tip = LoadPrefabComponent<StethoscopeTip>("Assets/_Project/Prefabs/Stethoscope.prefab");
            Assert.AreNotSame(tip.transform.root, tip.transform);
            Assert.AreEqual(LayerMask.NameToLayer(TrainerContentBuilder.TipLayer), tip.gameObject.layer);
            Assert.IsTrue(tip.GetComponent<Rigidbody>().isKinematic);
            Assert.IsTrue(tip.GetComponent<Collider>().isTrigger);
        }

        [Test]
        public void ContactSettingsAreValidated()
        {
            var config = ScriptableObject.CreateInstance<SessionConfig>();
            config.Contact.settleSeconds = -1f;
            CollectionAssert.Contains(config.Validate(), "contact times cannot be negative");
            Object.DestroyImmediate(config);
        }

        // Every rounded box was once inside out: only its underside drew, with no direct light on it.
        [Test]
        public void GeneratedBoxesFaceOutward()
        {
            var mesh = UnityEditor.AssetDatabase.LoadAssetAtPath<Mesh>("Assets/_Project/Art/Meshes/CouchPaper.asset");
            Assert.IsNotNull(mesh);
            var vertices = mesh.vertices;
            var normals = mesh.normals;
            var triangles = mesh.triangles;
            for (int i = 0; i < triangles.Length; i += 3)
            {
                int a = triangles[i], b = triangles[i + 1], c = triangles[i + 2];
                var face = Vector3.Cross(vertices[b] - vertices[a], vertices[c] - vertices[a]);
                if (face.sqrMagnitude < 1e-16f) continue;
                Assert.That(Vector3.Dot(face, normals[a] + normals[b] + normals[c]), Is.GreaterThan(0f));
            }
        }
    }
}
