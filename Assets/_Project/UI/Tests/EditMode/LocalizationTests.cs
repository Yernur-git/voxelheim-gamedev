using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI;
using Voxelheim.Core;
using Voxelheim.Persistence;
using Voxelheim.Services;

namespace Voxelheim.UI.Tests
{
    public class UiTableTests
    {
        private static LocalizationTable LoadUiTable()
        {
            var asset = Resources.Load<TextAsset>("Localization/ui");
            Assert.IsNotNull(asset, "Assets/_Project/UI/Resources/Localization/ui.json is missing");
            var table = JsonUtility.FromJson<LocalizationTable>(asset.text);
            Assert.IsNotNull(table?.entries);
            return table;
        }

        [Test]
        public void Every_key_has_non_empty_en_ru_kk()
        {
            var table = LoadUiTable();
            Assert.Greater(table.entries.Count, 50);
            var keys = new HashSet<string>();
            foreach (var entry in table.entries)
            {
                Assert.IsFalse(string.IsNullOrWhiteSpace(entry.key), "empty key");
                Assert.IsTrue(keys.Add(entry.key), "duplicate key " + entry.key);
                Assert.IsFalse(string.IsNullOrWhiteSpace(entry.en), entry.key + " en");
                Assert.IsFalse(string.IsNullOrWhiteSpace(entry.ru), entry.key + " ru");
                Assert.IsFalse(string.IsNullOrWhiteSpace(entry.kk), entry.key + " kk");
            }
        }

        [Test]
        public void Format_placeholders_match_in_all_languages()
        {
            var placeholder = new Regex(@"\{\d+\}");
            foreach (var entry in LoadUiTable().entries)
            {
                var en = placeholder.Matches(entry.en).Cast<Match>().Select(m => m.Value).OrderBy(v => v).ToArray();
                CollectionAssert.AreEquivalent(en, placeholder.Matches(entry.ru).Cast<Match>().Select(m => m.Value).ToArray(), entry.key + " ru");
                CollectionAssert.AreEquivalent(en, placeholder.Matches(entry.kk).Cast<Match>().Select(m => m.Value).ToArray(), entry.key + " kk");
            }
        }

        [Test]
        public void Ships_item_names_but_no_race_or_faction_keys()
        {
            var keys = new HashSet<string>(LoadUiTable().entries.Select(e => e.key));
            var ids = new[] { "item.wood", "item.stone", "item.iron_ore", "item.sword", "item.axe", "item.staff", "item.potion_health", "item.potion_mana" };
            foreach (var id in ids) Assert.IsTrue(keys.Contains(LocalizationKeys.NameOf(id)), id + ".name");

            // race.* lives in Progression's table, faction.* in World's (LocalizationKeys rules).
            foreach (var key in keys)
            {
                Assert.IsTrue(LocalizationKeys.IsAllowedInArea(key, "UI"), key + " may not be defined in UI's table");
            }
        }

        [Test]
        public void Ships_messages_of_every_potion_and_faction_result()
        {
            var keys = new HashSet<string>(LoadUiTable().entries.Select(e => e.key));
            foreach (var key in new[]
                     {
                         "ui.inventory.used", "ui.inventory.use_dead", "ui.inventory.use_full", "ui.inventory.none_left", "ui.inventory.cannot_use",
                         "ui.faction.title", "ui.faction.hint", "ui.faction.confirm", "ui.faction.later", "ui.faction.joined", "ui.faction.choice_failed",
                     })
            {
                Assert.IsTrue(keys.Contains(key), key);
            }
        }

        [Test]
        public void Kazakh_texts_use_kazakh_letters_not_lookalikes()
        {
            var table = LoadUiTable();
            var kazakhLetters = "әғқңөұүһіӘҒҚҢӨҰҮҺІ";
            var withKazakhLetters = table.entries.Count(e => e.kk.IndexOfAny(kazakhLetters.ToCharArray()) >= 0);
            Assert.Greater(withKazakhLetters, table.entries.Count / 2);
            foreach (var entry in table.entries) Assert.IsFalse(entry.kk.Contains("?"), entry.key);
        }
    }

    public class LocalizationServiceTests
    {
        private const string Json = "{\"entries\":[" +
                                    "{\"key\":\"a\",\"en\":\"Apple\",\"ru\":\"Яблоко\",\"kk\":\"Алма\"}," +
                                    "{\"key\":\"only_en\",\"en\":\"English only\",\"ru\":\"\",\"kk\":\"\"}," +
                                    "{\"key\":\"fmt\",\"en\":\"Level {0}\",\"ru\":\"Уровень {0}\",\"kk\":\"Деңгей {0}\"}]}";

        [Test]
        public void Lookup_uses_current_language_then_english_then_fallback_then_key()
        {
            var service = new LocalizationService();
            Assert.AreEqual(3, service.AddTableJson(Json, "test"));
            Assert.AreEqual("Apple", service.Get("a"));
            Assert.IsTrue(service.SetLanguage(Languages.Kazakh));
            Assert.AreEqual("Алма", service.Get("a"));
            Assert.AreEqual("English only", service.Get("only_en"));
            Assert.AreEqual("Default", service.Get("missing", "Default"));
            Assert.AreEqual("missing.key", service.Get("missing.key"));
            Assert.AreEqual("Деңгей 4", service.Format("fmt", "Level {0}", 4));
        }

        [Test]
        public void Language_change_raises_event_once_and_rejects_unknown_codes()
        {
            var service = new LocalizationService();
            var events = new List<string>();
            service.LanguageChanged += events.Add;

            Assert.IsTrue(service.SetLanguage(Languages.Russian));
            Assert.IsTrue(service.SetLanguage(Languages.Russian));
            Assert.IsFalse(service.SetLanguage("de"));
            CollectionAssert.AreEqual(new[] { "ru" }, events);
            Assert.AreEqual("ru", service.Language);
        }

        [Test]
        public void Invalid_json_is_rejected_without_throwing()
        {
            var service = new LocalizationService();
            Assert.AreEqual(-1, service.AddTableJson("not json", "broken"));
            Assert.AreEqual(0, service.Count);
        }

        [Test]
        public void Loads_all_tables_from_resources()
        {
            var service = new LocalizationService();
            Assert.GreaterOrEqual(service.LoadAllFromResources(), 1);
            Assert.AreEqual("New Game", service.Get("ui.menu.new_game"));
        }
    }

    public class LocalizedTextTests
    {
        private readonly List<GameObject> _objects = new List<GameObject>();

        [TearDown]
        public void TearDown()
        {
            foreach (var go in _objects) UnityEngine.Object.DestroyImmediate(go);
            _objects.Clear();
        }

        [Test]
        public void Switching_language_updates_bound_texts()
        {
            var providerGo = new GameObject("Localization");
            _objects.Add(providerGo);
            var provider = providerGo.AddComponent<LocalizationProvider>();

            var textGo = new GameObject("Label", typeof(RectTransform));
            _objects.Add(textGo);
            var text = textGo.AddComponent<Text>();
            var localized = textGo.AddComponent<LocalizedText>();
            localized.SetKey("ui.menu.new_game", "New Game");
            localized.Bind(provider);

            Assert.AreEqual("New Game", text.text);
            provider.Service.SetLanguage(Languages.Russian);
            Assert.AreEqual("Новая игра", text.text);
            provider.Service.SetLanguage(Languages.Kazakh);
            Assert.AreEqual("Жаңа ойын", text.text);

            localized.SetKey("ui.no.such.key", "Fallback text");
            Assert.AreEqual("Fallback text", text.text);
        }

        [Test]
        public void Provider_is_the_core_language_source()
        {
            var providerGo = new GameObject("Localization");
            _objects.Add(providerGo);
            var provider = providerGo.AddComponent<LocalizationProvider>();
            var source = new InterfaceRef<ILanguageSource>(providerGo).Value;
            Assert.AreSame(provider, source, "an InterfaceRef<ILanguageSource> to the object finds the provider");

            var changes = new List<string>();
            source.LanguageChanged += changes.Add;
            Assert.AreEqual(LanguageCodes.English, source.Language);
            provider.Service.SetLanguage(Languages.Kazakh);
            Assert.AreEqual(LanguageCodes.Kazakh, source.Language);
            provider.Service.SetLanguage(Languages.English);
            CollectionAssert.AreEqual(new[] { "kk", "en" }, changes);

            source.LanguageChanged -= changes.Add;
            provider.Service.SetLanguage(Languages.Russian);
            Assert.AreEqual(2, changes.Count, "unsubscribed");
        }
    }

    public class SettingsSessionTests
    {
        private string _dir;

        [SetUp]
        public void SetUp() => _dir = Path.Combine(Path.GetTempPath(), "voxelheim-session-tests-" + Guid.NewGuid().ToString("N"));

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(_dir)) Directory.Delete(_dir, true);
        }

        [Test]
        public void Language_and_volumes_persist_and_are_applied_on_load()
        {
            var loc1 = new LocalizationService();
            var first = new SettingsSession(new SettingsStore(new PhysicalFileSystem(), _dir), loc1, null);
            first.Load();
            first.SetLanguage(Languages.Russian);
            first.SetMusicVolume(0.25f);
            first.SetSfxVolume(0.5f);
            Assert.AreEqual("ru", loc1.Language, "applied immediately");
            Assert.IsTrue(first.IsDirty);
            Assert.IsTrue(first.Save());
            Assert.IsFalse(first.IsDirty);

            var loc2 = new LocalizationService();
            float music = -1f, sfx = -1f;
            var second = new SettingsSession(new SettingsStore(new PhysicalFileSystem(), _dir), loc2, (m, s) =>
            {
                music = m;
                sfx = s;
            });
            second.Load();
            Assert.AreEqual("ru", second.Current.language);
            Assert.AreEqual("ru", loc2.Language);
            Assert.AreEqual(0.25f, music, 0.0001f);
            Assert.AreEqual(0.5f, sfx, 0.0001f);
        }

        [Test]
        public void Unsupported_language_in_file_falls_back_to_default()
        {
            Directory.CreateDirectory(_dir);
            File.WriteAllText(Path.Combine(_dir, SettingsStore.DefaultFileName), "{\"version\":1,\"language\":\"xx\",\"musicVolume\":0.5,\"sfxVolume\":0.5}");
            var session = new SettingsSession(new SettingsStore(new PhysicalFileSystem(), _dir), new LocalizationService(), null, Languages.Kazakh);
            session.Load();
            Assert.AreEqual("kk", session.Current.language);
        }
    }
}
