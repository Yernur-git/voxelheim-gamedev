using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Voxelheim.Player.Testing;
using Object = UnityEngine.Object;

namespace Voxelheim.Player.Tests
{
    /// <summary>Race looks of the Art Direction hero: per-part mesh swap on the shared rig (HeroAppearance).</summary>
    public class HeroRaceLookTests
    {
        private static readonly string[] Parts = { "AD_Hero_head", "AD_Hero_torso", "AD_Hero_arm_l", "AD_Hero_hand_r", "AD_Hero_cape_hem" };

        private readonly List<Object> _created = new List<Object>();
        private GameObject _hero;
        private Transform _model;
        private HeroAppearance _appearance;
        private MeshFilter[] _filters;
        private Mesh[] _human;
        private Dictionary<string, Mesh[]> _raceMeshes;
        private MeshFilter _weapon;

        [SetUp]
        public void SetUp()
        {
            // Hero root -> ModelPivot -> ModelAD -> HeroRig -> one part per bone; a weapon in the hand socket.
            _hero = Track(new GameObject("PlayerHero"));
            var pivot = new GameObject("ModelPivot").transform;
            pivot.SetParent(_hero.transform, false);
            _model = new GameObject("ModelAD").transform;
            _model.SetParent(pivot, false);
            _model.localScale = new Vector3(1f, 1f, 1f);
            var rig = new GameObject("HeroRig").transform;
            rig.SetParent(_model, false);
            _filters = Parts.Select(n => Part(n, rig)).ToArray();
            _human = _filters.Select(f => f.sharedMesh).ToArray();
            var socket = new GameObject("WeaponSocket").transform;
            socket.SetParent(_filters[3].transform, false);
            _weapon = Part("item.sword", socket);

            _raceMeshes = new Dictionary<string, Mesh[]>
            {
                { HeroAppearance.Elf, Parts.Select(n => NewMesh("elf_" + n)).ToArray() },
                { HeroAppearance.Orc, Parts.Select(n => NewMesh("orc_" + n)).ToArray() },
            };
            _appearance = _hero.AddComponent<HeroAppearance>();
            _appearance.SetModelRoot(_model);
            _appearance.SetRaceLooks(new List<HeroAppearance.RaceLook>
            {
                Look(HeroAppearance.Elf, 1.03f),
                Look(HeroAppearance.Orc, 1.06f),
            });
        }

        [TearDown]
        public void TearDown()
        {
            foreach (var o in _created)
            {
                if (o != null) Object.DestroyImmediate(o);
            }

            _created.Clear();
        }

        [Test]
        public void Each_race_gets_its_own_meshes_on_every_part()
        {
            foreach (var race in new[] { HeroAppearance.Elf, HeroAppearance.Orc })
            {
                _appearance.Apply(race);
                for (var i = 0; i < Parts.Length; i++) Assert.AreSame(_raceMeshes[race][i], _filters[i].sharedMesh, $"{race} {Parts[i]}");
            }

            Assert.AreEqual(Vector3.one * 1.06f, _model.localScale, "orc scale on the visual root");
            Assert.AreEqual(Vector3.one, _hero.transform.localScale, "the character root is never scaled");
            Assert.AreEqual(Vector3.one, _model.parent.localScale, "the pivot is never scaled");
        }

        [Test]
        public void Human_restores_the_models_own_meshes_and_scale()
        {
            _appearance.Apply(HeroAppearance.Orc);
            _appearance.Apply(HeroAppearance.Human);
            for (var i = 0; i < Parts.Length; i++) Assert.AreSame(_human[i], _filters[i].sharedMesh, Parts[i]);
            Assert.AreEqual(Vector3.one, _model.localScale);

            _appearance.Apply(HeroAppearance.Elf);
            Assert.AreEqual(Vector3.one * 1.03f, _model.localScale);
            _appearance.Apply(null);
            Assert.AreEqual(HeroAppearance.Human, _appearance.RaceId, "empty race = human");
            for (var i = 0; i < Parts.Length; i++) Assert.AreSame(_human[i], _filters[i].sharedMesh, Parts[i]);
        }

        [Test]
        public void Unknown_race_shows_the_human_look()
        {
            _appearance.Apply(HeroAppearance.Elf);
            _appearance.Apply("race.dwarf");
            for (var i = 0; i < Parts.Length; i++) Assert.AreSame(_human[i], _filters[i].sharedMesh, Parts[i]);
            Assert.AreEqual(Vector3.one, _model.localScale);
        }

        [Test]
        public void Applying_the_same_race_twice_changes_nothing()
        {
            _appearance.Apply(HeroAppearance.Orc);
            var changes = _appearance.LookChanges;
            var marker = NewMesh("marker");
            _filters[0].sharedMesh = marker; // would be overwritten if the look were applied again

            _appearance.Apply(HeroAppearance.Orc);
            Assert.AreEqual(changes, _appearance.LookChanges);
            Assert.AreSame(marker, _filters[0].sharedMesh, "no work when the race did not change");

            _appearance.Apply(HeroAppearance.Elf);
            Assert.AreEqual(changes + 1, _appearance.LookChanges);
            Assert.AreSame(_raceMeshes[HeroAppearance.Elf][0], _filters[0].sharedMesh);
        }

        [Test]
        public void Weapon_in_the_socket_and_unnamed_parts_are_left_alone()
        {
            var weaponMesh = _weapon.sharedMesh;
            _appearance.Apply(HeroAppearance.Orc);
            _appearance.Apply(HeroAppearance.Human);
            Assert.AreSame(weaponMesh, _weapon.sharedMesh);
        }

        [Test]
        public void Progression_race_change_swaps_the_look()
        {
            var services = Track(new GameObject("Services"));
            var progression = services.AddComponent<StubProgression>();
            _appearance.SetSource(progression);
            Assert.AreSame(_human[0], _filters[0].sharedMesh, "starts as the stub's race (human)");

            Assert.IsTrue(progression.TryStartNewCharacter(HeroAppearance.Orc));
            Assert.AreEqual(HeroAppearance.Orc, _appearance.RaceId);
            for (var i = 0; i < Parts.Length; i++) Assert.AreSame(_raceMeshes[HeroAppearance.Orc][i], _filters[i].sharedMesh, Parts[i]);

            Assert.IsTrue(progression.TryStartNewCharacter(HeroAppearance.Elf));
            for (var i = 0; i < Parts.Length; i++) Assert.AreSame(_raceMeshes[HeroAppearance.Elf][i], _filters[i].sharedMesh, Parts[i]);
            _appearance.SetSource(null);
        }

        [Test]
        public void Old_model_part_toggle_still_works_next_to_the_looks()
        {
            var human = Part("human_head", _model);
            var orc = Part("orc_head", _model);
            _appearance.Apply(HeroAppearance.Orc);
            Assert.IsFalse(human.gameObject.activeSelf);
            Assert.IsTrue(orc.gameObject.activeSelf);
            _appearance.Apply(HeroAppearance.Human);
            Assert.IsTrue(human.gameObject.activeSelf);
            Assert.IsFalse(orc.gameObject.activeSelf);
        }

        [Test]
        public void A_model_without_looks_is_not_touched()
        {
            var plain = Track(new GameObject("PlainHero"));
            var model = new GameObject("Model").transform;
            model.SetParent(plain.transform, false);
            model.localScale = Vector3.one * 2f;
            var head = Part("AD_Hero_head", model);
            var mesh = head.sharedMesh;
            var appearance = plain.AddComponent<HeroAppearance>();
            appearance.SetModelRoot(model);
            appearance.Apply(HeroAppearance.Orc);
            Assert.AreSame(mesh, head.sharedMesh);
            Assert.AreEqual(Vector3.one * 2f, model.localScale);
        }

        [Test]
        public void Built_AD_hero_has_a_complete_look_for_elf_and_orc()
        {
            const string path = "Assets/_Project/ArtDirection/Prefabs/PlayerHero_AD.prefab";
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (prefab == null) Assert.Ignore(path + " not built yet");
            var appearance = prefab.GetComponent<HeroAppearance>();
            var model = prefab.transform.Find("ModelPivot/ModelAD");
            Assert.IsNotNull(model, "ModelPivot/ModelAD");
            var filters = model.GetComponentsInChildren<MeshFilter>(true);
            Assert.AreEqual(17, filters.Length, "AD_HeroAnim parts");
            foreach (var race in new[] { HeroAppearance.Elf, HeroAppearance.Orc })
            {
                var look = appearance.RaceLooks.FirstOrDefault(l => l.raceId == race);
                Assert.IsNotNull(look, race + " look (run ArtPlayableBuilder.BuildRaceLooksAndWeapons)");
                Assert.Greater(look.scale, 1f, race + " scale");
                foreach (var f in filters)
                {
                    var part = look.parts.FirstOrDefault(p => p.part == f.gameObject.name);
                    Assert.IsNotNull(part.mesh, $"{race} {f.gameObject.name}");
                    Assert.AreNotSame(f.sharedMesh, part.mesh, $"{race} {f.gameObject.name} differs from the human mesh");
                }
            }

            Assert.IsFalse(appearance.RaceLooks.Any(l => l.raceId == HeroAppearance.Human), "human = the model's own meshes");
        }

        // ------------------------------------------------------------------ helpers

        private HeroAppearance.RaceLook Look(string race, float scale)
        {
            var meshes = _raceMeshes[race];
            return new HeroAppearance.RaceLook
            {
                raceId = race,
                scale = scale,
                parts = Parts.Select((n, i) => new HeroAppearance.PartMesh { part = n, mesh = meshes[i] }).ToList(),
            };
        }

        private MeshFilter Part(string name, Transform parent)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var filter = go.AddComponent<MeshFilter>();
            filter.sharedMesh = NewMesh(name + "_mesh");
            go.AddComponent<MeshRenderer>();
            return filter;
        }

        private Mesh NewMesh(string name) => Track(new Mesh { name = name });

        private T Track<T>(T o) where T : Object
        {
            _created.Add(o);
            return o;
        }
    }

    public class WeaponVariantVisualTests
    {
        private static readonly string[] VariantIds = { "item.knight_sword", "item.hunter_axe", "item.rune_staff" };

        [Test]
        public void Spawn_applies_the_entry_scale_and_material()
        {
            var model = GameObject.CreatePrimitive(PrimitiveType.Cube);
            var socket = new GameObject("Socket");
            var material = new Material(Shader.Find("Hidden/InternalErrorShader") ?? Shader.Find("Standard"));
            try
            {
                var entry = new WeaponVisualLibrary.Entry { itemId = "item.knight_sword", prefab = model, scale = 1.15f, material = material, family = "item.sword" };
                var go = WeaponVisualLibrary.Spawn(entry, socket.transform);
                Assert.AreEqual(Vector3.one * 1.15f, go.transform.localScale);
                Assert.AreSame(material, go.GetComponent<Renderer>().sharedMaterial);

                var plain = WeaponVisualLibrary.Spawn(new WeaponVisualLibrary.Entry { itemId = "item.sword", prefab = model }, socket.transform);
                Assert.AreEqual(Vector3.one, plain.transform.localScale, "scale 0 (old entries) = model size");
                Assert.AreSame(model.GetComponent<Renderer>().sharedMaterial, plain.GetComponent<Renderer>().sharedMaterial);
            }
            finally
            {
                Object.DestroyImmediate(socket);
                Object.DestroyImmediate(model);
                Object.DestroyImmediate(material);
            }
        }

        [Test]
        public void Family_maps_variants_to_their_base_weapon()
        {
            var library = ScriptableObject.CreateInstance<WeaponVisualLibrary>();
            try
            {
                var so = new SerializedObject(library);
                var entries = so.FindProperty("entries");
                entries.arraySize = 2;
                entries.GetArrayElementAtIndex(0).FindPropertyRelative("itemId").stringValue = "item.axe";
                entries.GetArrayElementAtIndex(1).FindPropertyRelative("itemId").stringValue = "item.hunter_axe";
                entries.GetArrayElementAtIndex(1).FindPropertyRelative("family").stringValue = "item.axe";
                so.ApplyModifiedPropertiesWithoutUndo();
                Assert.AreEqual("item.axe", library.FamilyOf("item.hunter_axe"));
                Assert.AreEqual("item.axe", library.FamilyOf("item.axe"));
                Assert.AreEqual("item.unknown", library.FamilyOf("item.unknown"));
                Assert.IsNull(library.FamilyOf(null));
            }
            finally
            {
                Object.DestroyImmediate(library);
            }
        }

        [TestCase("Assets/_Project/ArtDirection/Data/AD_WeaponVisualLibrary.asset")]
        [TestCase("Assets/_Project/Player/Data/WeaponVisualLibrary.asset")]
        public void Built_library_shows_the_new_weapons_with_their_base_models(string path)
        {
            var library = AssetDatabase.LoadAssetAtPath<WeaponVisualLibrary>(path);
            if (library == null) Assert.Ignore(path + " not built yet");
            var bases = new Dictionary<string, string> { { "item.knight_sword", "item.sword" }, { "item.hunter_axe", "item.axe" }, { "item.rune_staff", "item.staff" } };
            foreach (var id in VariantIds)
            {
                Assert.IsTrue(library.TryGet(id, out var entry), $"{path}: {id} (rebuild the library)");
                Assert.IsTrue(library.TryGet(bases[id], out var baseEntry), bases[id]);
                Assert.AreSame(baseEntry.prefab, entry.prefab, id + " reuses the base model");
                Assert.AreEqual(baseEntry.localEulerAngles, entry.localEulerAngles, id + " grip pose");
                Assert.AreEqual(bases[id], library.FamilyOf(id));
                Assert.GreaterOrEqual(entry.scale, 1f, id);
            }

            library.TryGet("item.knight_sword", out var knight);
            Assert.Greater(knight.scale, 1f, "the knight sword is bigger than the sword");
        }
    }
}
