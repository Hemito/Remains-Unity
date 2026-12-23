import csv
import json
from pathlib import Path
from tempfile import TemporaryDirectory
import unittest
from copy import deepcopy
from review import packet, unique, validate, write_sheet


class ReviewTests(unittest.TestCase):
    def setUp(self):
        self.data = {
            "schema": 2, "contexts": {"Table/a": "Приказ"},
            "codes": ["ru", "en"],
            "rows": {"Table/a": {"ru": "Доклад.", "en": "Report"},
                     "Table/b": {"ru": "Сэр, @lp!|Сэр, @lp!", "en": None},
                     "Table/c": {"ru": "Бой", "en": "Battle"}},
            "scenes": {"meeting": {"title": None, "lines": [
                {"key": "Table/a", "role": "boss"}, {"key": "Table/b", "role": "guard"}]}}}
        self.guide = {"instructions": [], "scenes": {"meeting": "Сцена"}}
        self.job = packet(self.data, self.guide, "en", scene="meeting")
        self.answer = {"language": "en", "revision": self.job["revision"],
                       "translations": {"Table/b": "Sir, @lp!|Sir, @lp!", "Table/a": "Report!"}}

    def test_place_trial_and_shared_goal(self):
        title = "Remains.Original/map:lift[0]/n[0]"
        hint = "Remains.Original/map:lift[0]/info[0]"
        clue = "Remains.Original/map:lift[0]/help[0]"
        goal = "Remains.UI/trial.goal.safe"
        region = "Remains.Original/map:random_stable[0]/n[0]"
        self.data["trials"] = {"lift": dict(title=title, region=region, goal=goal, hint=hint, clue=clue,
                                             count=1, waves=0)}
        for key in [title, hint, clue, region, goal]:
            self.data["contexts"][key] = "Испытание"
            self.data["rows"][key] = dict(ru="Падение", en=None)
        with self.assertRaisesRegex(ValueError, "--place lift"):
            packet(self.data, self.guide, "en", keys=[hint])
        job = packet(self.data, self.guide, "en", place="lift")
        self.assertEqual([title, region, goal, hint, clue], [line["key"] for line in job["lines"]])
        self.assertEqual([title, hint, clue], [line["key"] for line in job["lines"] if line["translate"]])
        answer = dict(language="en", revision=job["revision"],
                      translations={title: "Fall", hint: "Fall faster", clue: "Third teleporter"})
        self.assertEqual(3, len(validate(job, answer)["entries"]))
        del self.data["rows"][clue]
        with self.assertRaisesRegex(ValueError, "Нет строки места"):
            packet(self.data, self.guide, "en", place="lift")

    def test_place_references_are_read_only(self):
        title = "Remains.Original/map:art[0]/n[0]"
        line = "Remains.Original/txt:storyStorm3[0]/n[0]"
        self.data["rows"][title] = dict(ru="Форт Рокс", en="Fort Rocks")
        self.data["rows"][line] = dict(ru="Подойти к форту Рокс", en="Approach Fort Rocks")
        self.data["contexts"].update({title: "Карта", line: "Поручение"})
        self.guide["placeTerms"] = {"art": "Рокс"}
        self.data["trials"] = {}
        job = packet(self.data, self.guide, "en", place="art")
        self.assertEqual([title, line], [x["key"] for x in job["lines"]])
        self.assertFalse(job["lines"][1]["translate"])
        self.assertEqual(["Fort Rocks"], packet(self.data, self.guide, "en", keys=[line])["terms"]["Форт Рокс"])

    def test_unit_article_and_speakers(self):
        title = "Remains.Original/unit:raider2[0]/n[0]"
        info = "Remains.Original/unit:raider2[0]/info[0]"
        group = "Remains.Original/unit:raider[0]/n[0]"
        for key in (title, info, group):
            self.data["contexts"][key] = "Противник"
            self.data["rows"][key] = dict(ru="Бродяга", en=None)
        with self.assertRaisesRegex(ValueError, "--unit raider2"):
            packet(self.data, self.guide, "en", keys=[info])
        with self.assertRaisesRegex(ValueError, "ключами говорящих"):
            packet(self.data, self.guide, "en", unit="raider2")
        a, b = self.data["scenes"]["meeting"]["lines"]
        self.data["contexts"]["Table/b"] = "Диалог"
        a.update(speakerKey=group, role="raider2")
        b.update(speakerKey=title, role="guard")
        job = packet(self.data, self.guide, "en", unit="raider2")
        self.assertEqual([title, info, group, "Table/b"], [line["key"] for line in job["lines"]])
        self.assertEqual([title, info], [line["key"] for line in job["lines"] if line["translate"]])
        answer = dict(language="en", revision=job["revision"], translations={title: "Rogue", info: "A bandit."})
        self.assertEqual(2, len(validate(job, answer)["entries"]))
        del self.data["rows"][info]
        job = packet(self.data, self.guide, "en", unit="raider2")
        self.assertEqual([title], [line["key"] for line in job["lines"] if line["translate"]])

    def test_pip_commands(self):
        names = ["invupr1[0]/n[0]", "him[0]/n[0]"]
        self.guide["pip"] = {"sample": {"brief": "Подсказки", "keys": names}}
        a, b = ["Remains.Original/pip:" + key for key in names]
        self.data["rows"][a] = dict(ru="Выбрать@Слот @1-@2", en=None)
        self.data["rows"][b] = dict(ru="C Химия", en=None)
        self.data["contexts"].update({a: "Оружие", b: "Категория"})
        with self.assertRaisesRegex(ValueError, "--pip sample"):
            packet(self.data, self.guide, "en", keys=[a])
        job = packet(self.data, self.guide, "en", pip="sample")
        self.assertEqual([a, b], [line["key"] for line in job["lines"]])
        answer = dict(language="en", revision=job["revision"],
                      translations={a: "Select@Slot @1-@2", b: "C Chemicals"})
        self.assertEqual(2, len(validate(job, answer)["entries"]))
        for key, wrong in [(a, "Select Slot @1-@2"), (a, "Select@Slot 1-0"), (a, "Select @1@Slot @2"),
                           (a, "Select@@1-@2@"), (b, "D Chemicals")]:
            bad = deepcopy(answer)
            bad["translations"][key] = wrong
            with self.assertRaises(ValueError):
                validate(job, bad)
        del self.data["rows"][a]
        with self.assertRaisesRegex(ValueError, "Нет строки ПипБака"):
            packet(self.data, self.guide, "en", pip="sample")

    def test_interaction_group(self):
        hint = "Remains.Original/gui:infosats[0]/n[0]"
        ending = "Remains.Original/gui:end_bad[0]/n[0]"
        self.data["rows"][hint] = dict(ru="@1 цель@@2 отмена", en="@1 aim@@2 cancel")
        self.data["rows"][ending] = dict(ru="@lp пала", en="@lp fell. Goodbye, @lp.")
        self.data["contexts"].update({hint: "Команды", ending: "Финал"})
        self.guide["interactions"] = {"test": dict(brief="Тест", keys=[hint, ending],
                                                    nameUses={ending: {"en": 2}})}
        job = packet(self.data, self.guide, "en", interaction="test")
        values = {x["key"]: x["current"] for x in job["lines"]}
        answer = dict(language="en", revision=job["revision"], translations=values)
        self.assertEqual(len(validate(job, answer)["entries"]), 2)
        for k, bad in [(ending, "@lp fell."), (hint, "@1 aim @2 cancel"), (hint, "@2 aim@@1 cancel")]:
            with self.assertRaises(ValueError):
                validate(job, dict(answer, translations={**values, k: bad}))
        with self.assertRaisesRegex(ValueError, "interaction"):
            packet(self.data, self.guide, "en", keys=[hint])
        del self.data["contexts"][hint]
        with self.assertRaisesRegex(ValueError, "контекста"):
            packet(self.data, self.guide, "en", interaction="test")

    def test_numbered_shortcut(self):
        for name, number in [("Weapon", "10"), ("Spell", "3")]:
            key = "Remains.Original/key:key" + name + number + "[0]/n[0]"
            self.data["rows"][key] = dict(ru="Слот " + number, en="Slot " + number)
            self.data["contexts"][key] = "Номер ячейки"
            self.guide["interactions"] = {"originalKeys": dict(brief="Тест", keys=[key])}
            job = packet(self.data, self.guide, "en", interaction="originalKeys")
            answer = dict(language="en", revision=job["revision"])
            wide = number.translate(str.maketrans("103", "１０３"))
            validate(job, dict(answer, translations={key: "Slot " + wide}))
            for bad in ["Slot", "Slot 4", "Slot " + number + " or 4"]:
                with self.assertRaisesRegex(ValueError, "номер"):
                    validate(job, dict(answer, translations={key: bad}))

    def test_interaction_coverage(self):
        here = Path(__file__).resolve().parent
        source = here.parents[1] / "RemainsUnity/Assets/Remains/Editor/LocalizationSources"
        groups = json.loads((here / "context-guide.json").read_text(encoding="utf-8-sig"))["interactions"]
        assigned = [key for group in groups.values() for key in group["keys"]]
        self.assertEqual(len(set(assigned)), len(assigned))
        self.assertTrue(all(0 < len(group["keys"]) <= 100 for group in groups.values()))

        def originals(code):
            pack = json.loads((source / (code + ".json")).read_text(encoding="utf-8-sig"))
            return {"Remains.Original/" + entry["key"]: entry["text"]
                    for lang in pack["languages"] for entry in lang["entries"]}

        ru = originals("ru")
        for key in ru:
            if key.startswith(("Remains.Original/obj:", "Remains.Original/key:", "Remains.Original/advice[")):
                self.assertIn(key, assigned)
        for file, code in [("jp", "ja"), ("zh", "zh-Hans")]:
            translations = originals(file)
            for key, counts in groups["campaign"]["nameUses"].items():
                self.assertEqual(translations[key].count("@lp"), counts.get(code, ru[key].count("@lp")))

    def test_pip_screen_coverage(self):
        here = Path(__file__).resolve().parent
        source = here.parents[1] / "RemainsUnity/Assets/Remains/Editor/LocalizationSources/ru.json"
        guide = json.loads((here / "context-guide.json").read_text(encoding="utf-8-sig"))
        # These labels are translated together with their effects or items.
        related = {"recipe", "scheme1"}
        for prefix, start, stop in [("am_", 1, 10), ("ammomod_", 1, 10), ("ad", 0, 4), ("drunk", 1, 5)]:
            related.update(prefix + str(i) for i in range(start, stop))
        data = json.loads(source.read_text(encoding="utf-8-sig"))
        expected = [entry["key"][4:] for lang in data["languages"] for entry in lang["entries"]
                    if entry["key"].startswith("pip:") and entry["key"][4:].split("[")[0] not in related]
        self.assertCountEqual(expected, [k for group in guide["pip"].values() for k in group["keys"]])

    def test_effect_family(self):
        self.data["afterEffects"] = {"dash": "post_dash", "ultradash": "post_dash"}
        for name in ("dash", "ultradash", "post_dash", "post_dash_ad"):
            key = f"Remains.Original/eff:{name}[0]/n[0]"
            self.data["rows"][key] = dict(ru="Дэш", en="Dash")
            self.data["contexts"][key] = "Эффект"
        for stage in range(4):
            key = f"Remains.Original/pip:ad{stage}[0]/n[0]"
            self.data["rows"][key] = dict(ru="Степень", en="Stage")
            self.data["contexts"][key] = "Степень зависимости"
        job = packet(self.data, self.guide, "en", effect="dash")
        self.assertEqual(job, packet(self.data, self.guide, "en", effect="post_dash_ad"))
        self.assertEqual(len(job["lines"]), 8)
        self.assertEqual(sum(row["translate"] for row in job["lines"]), 4)
        with self.assertRaisesRegex(ValueError, "--effect"):
            packet(self.data, self.guide, "en", keys=[job["lines"][0]["key"]])
        del self.data["contexts"][job["lines"][2]["key"]]
        with self.assertRaisesRegex(ValueError, "контекста"):
            packet(self.data, self.guide, "en", effect="ultradash")

    def test_effect_bindings(self):
        self.data["afterEffects"] = {}
        key = "Remains.Original/eff:spell_port[0]/info[0]"
        self.data["rows"][key] = dict(ru="Нажмите @1", en="Press @1")
        self.data["contexts"][key] = "Телепортация"
        job = packet(self.data, self.guide, "en", effect="spell_port")
        with self.assertRaises(ValueError):
            validate(job, dict(language="en", revision=job["revision"], translations={key: "Press T"}))

    def test_item_and_recipe(self):
        title = "Remains.Original/item:pie[0]/n[0]"
        recipe = "Remains.Original/pip:recipe[0]/n[0]"
        info = "Remains.Original/item:pie[0]/info[0]"
        alias = "Remains.Items/pie/name"
        scheme = "Remains.Items/item:s_pie/name"
        self.data.update(weapons={}, itemTitles={alias: [title], scheme: [recipe, " «", title, "»"]})
        for key, ru, en in [(title, "Пирог", "Pie"), (info, "Здоровье +#1", "Health +#1"),
                            (alias, "Пирог", "Pie"), (recipe, "Рецепт", "Recipe"),
                            (scheme, "Рецепт «Пирог»", "Recipe «Pie»")]:
            self.data["rows"][key] = dict(ru=ru, en=en)
            self.data["contexts"][key] = "Кухня"
        for group, answers, value in [("item:pie", {title: "Tart", info: "Health +#1"}, "Recipe «Tart»"),
                                      ("pip:recipe", {recipe: "Formula"}, "Formula «Pie»")]:
            job = packet(self.data, self.guide, "en", item_id=group)
            result = validate(job, dict(language="en", revision=job["revision"], translations=answers))
            derived = next(row for row in result["entries"] if row["key"] == "item:s_pie/name")
            self.assertEqual(value, derived["translations"]["en"])
            self.assertEqual("Рецепт «Пирог»", derived["russian"])
        with self.assertRaisesRegex(ValueError, "--item item:pie"):
            packet(self.data, self.guide, "en", keys=[scheme])
        job = packet(self.data, self.guide, "en", item_id="item:pie")
        with self.assertRaises(ValueError):
            validate(job, dict(language="en", revision=job["revision"], translations={title: "Pie", info: "Health +5"}))

    def test_weapon_model(self):
        title, info, grade, alias = "Weapon/name", "Weapon/info", "Weapon/grade", "Items/name"
        self.data["weapons"] = {"x": [
            dict(key=title, info=info, copies=[dict(key=alias, suffix=" - II")]),
            dict(key=grade, info=None, copies=[])]}
        for key in (title, info, grade, alias):
            self.data["contexts"][key] = "Модель"
            self.data["rows"][key] = {"ru": "Луч", "en": "Ray"}
        self.data["rows"][alias] = {"ru": "Луч - II", "en": "Ray - II"}
        self.data["rows"][grade] = {"ru": "Имя", "en": "Hard|Soft"}
        job = packet(self.data, self.guide, "en", weapon="x")
        self.assertEqual([title, info, grade], [r["key"] for r in job["lines"] if r["translate"]])
        answer = {"revision": job["revision"], "language": "en",
                  "translations": {title: "Beam", info: "A powerful beam.", grade: "First|Second"}}
        result = validate(job, answer)["entries"]
        self.assertEqual("Beam - II", next(x for x in result if x["table"] == "Items")["translations"]["en"])
        for bad in ("One", "|Two", "One| ", "One|Two|Three"):
            answer["translations"][grade] = bad
            with self.assertRaises(ValueError):
                validate(job, answer)
        with self.assertRaises(ValueError):
            packet(self.data, self.guide, "en", keys=[alias])
        del self.data["contexts"][alias]
        with self.assertRaises(ValueError):
            packet(self.data, self.guide, "en", weapon="x")

    def test_speech(self):
        prefix = "Remains.Original/replic[0]/rep:merc[7]/r["
        group = [prefix + str(n) + "]" for n in range(11)]
        for key in reversed(group):
            self.data["rows"][key] = {"ru": "Ранен#|а#, @lp!", "en": "Hit, @lp!"}
            self.data["contexts"][key] = "Наёмник ранен"
        job = packet(self.data, self.guide, "en", speech="merc.7")
        self.assertEqual(group, [line["key"] for line in job["lines"]])
        answer = {"revision": job["revision"], "language": "en",
                  "translations": {key: "Hit, @lp!" for key in group}}
        validate(job, answer)
        for invalid in ("Hit!", "Hit|Hurt, @lp!", "H#|#it, @lp!", "#@lp|x#!", "Hit#|s, @lp!"):
            answer["translations"][group[0]] = invalid
            with self.assertRaises(ValueError):
                validate(job, answer)
        with self.assertRaisesRegex(ValueError, "--speech"):
            packet(self.data, self.guide, "en", keys=group[:1])
        del self.data["rows"][group[5]]
        with self.assertRaisesRegex(ValueError, "Пропуск"):
            packet(self.data, self.guide, "en", speech="merc.7")

    def test_speech_preserves_existing_gender(self):
        key = "Remains.Original/replic[0]/rep:merc[7]/r[0]"
        self.data["rows"][key] = {"ru": "Ранен#|а#!", "uk": "Поранен#ий|а#!"}
        self.data["codes"].append("uk")
        self.data["contexts"][key] = "Ранение"
        job = packet(self.data, self.guide, "uk", speech="merc.7")
        answer = {"language": "uk", "revision": job["revision"], "translations": {key: "Я поранен#ий|а#!"}}
        validate(job, answer)
        answer["translations"][key] = "Я поранений!"
        with self.assertRaisesRegex(ValueError, "формы"):
            validate(job, answer)

    def test_exact_keys_even_when_reordered(self):
        out = validate(self.job, self.answer)
        self.assertEqual(["a", "b"], [row["key"] for row in out["entries"]])
        self.assertEqual("Report!", out["entries"][0]["translations"]["en"])
        self.assertTrue(out["entries"][0]["replaceExisting"])
        self.assertNotIn("replaceExisting", out["entries"][1])

    def test_missing_extra_duplicate(self):
        for keys in [{"Table/a": "Report!"}, {**self.answer["translations"], "Table/c": "Battle"}]:
            with self.assertRaises(ValueError):
                validate(self.job, {**self.answer, "translations": keys})
        with self.assertRaises(ValueError):
            json.loads('{"Table/a":"first","Table/a":"second"}', object_pairs_hook=unique)

    def test_translation_with_its_own_mild_variant(self):
        self.data["rows"]["Table/a"] = {"ru": "Кто ты, @lp?", "en": "Who the hell are you, @lp?|Who are you, @lp?"}
        job = packet(self.data, self.guide, "en", scene="meeting")
        self.answer["revision"] = job["revision"]
        for invalid in ("Who are you, @lp?", "Who, @lp?|Who?", "Who, @lp?|"):
            self.answer["translations"]["Table/a"] = invalid
            with self.assertRaises(ValueError):
                validate(job, self.answer)
        self.answer["translations"]["Table/a"] = "Who the hay are you, @lp?|Who are you, @lp?"
        validate(job, self.answer)

    def test_numbered_recording_and_description_argument(self):
        self.data["rows"]["Table/a"] = {"ru": "Запись 1", "en": "|Recording #1"}
        job = packet(self.data, self.guide, "en", scene="meeting")
        self.answer["revision"] = job["revision"]
        self.answer["translations"]["Table/a"] = "Recording #1"
        validate(job, self.answer)
        self.data["rows"]["Table/c"]["ru"] = "Бонус #1"
        job = packet(self.data, self.guide, "en", keys=["Table/c"])
        with self.assertRaises(ValueError):
            validate(job, dict(language="en", revision=job["revision"], translations={"Table/c": "Bonus"}))

    def test_tokens_in_each_variant(self):
        for bad in ["", " ", "No", "Sir!|@lp @lp", "Sir!|@lp", "@lp|@lp{0}", "Сэр, @lp!|Сэр, @lp!"]:
            self.answer["translations"]["Table/b"] = bad
            with self.assertRaises(ValueError):
                validate(self.job, self.answer)

    def test_context_change_invalidates_whole_answer(self):
        for part in ["speaker", "note", "line"]:
            data, guide = deepcopy(self.data), deepcopy(self.guide)
            if part == "speaker":
                data["scenes"]["meeting"]["lines"][0]["role"] = "stranger"
            elif part == "note":
                data["contexts"]["Table/a"] = "Заголовок документа"
            else:
                data["rows"]["Table/a"]["ru"] = "Доклад!"
            with self.assertRaises(ValueError):
                validate(packet(data, guide, "en", scene="meeting"), self.answer)

    def test_shared_context_first(self):
        with TemporaryDirectory() as folder:
            path = Path(folder) / "review.csv"
            write_sheet(path, self.job)
            with path.open(encoding="utf-8-sig", newline="") as stream:
                header, first, second = csv.reader(stream, delimiter=";")
            self.assertEqual("Контекст", header[0])
            self.assertEqual("Приказ", first[0])
            self.assertEqual("", second[0])
            self.assertEqual("Сцена", second[-1])
            self.assertEqual("context", next(iter(self.job["lines"][0])))
        self.data["schema"] = 1
        with self.assertRaises(ValueError):
            packet(self.data, self.guide, "en", scene="meeting")

    def test_replayed_line(self):
        self.data["scenes"]["playback"] = {"title": None, "lines": [
            {"key": "Table/a", "role": "pip", "speaker": {"ru": "ПипБак"}}]}
        copy = packet(self.data, self.guide, "en", scene="playback")
        self.assertEqual("Приказ", copy["brief"])
        self.assertEqual("boss", copy["lines"][0]["alsoIn"][0]["role"])
        job = packet(self.data, self.guide, "en", scene="meeting")
        self.assertNotEqual(job["revision"], self.job["revision"])
        self.assertNotIn("alsoIn", job["lines"][1])
        with TemporaryDirectory() as folder:
            path = Path(folder) / "review.csv"
            write_sheet(path, job)
            with path.open(encoding="utf-8-sig", newline="") as stream:
                row = next(csv.DictReader(stream, delimiter=";"))
            self.assertEqual("playback · 1 · ПипБак", row["Другие сцены"])

    def test_journal(self):
        self.data["rows"]["Table/d"] = {"ru": "Заказ", "en": "Order"}
        self.data["rows"]["Table/e"] = {"ru": "Описание", "en": "Full|Mild"}
        self.data["quests"] = {"hunt": {"title": "Table/d", "lines": [
            {"key": "Table/e", "role": "Описание", "description": True},
            {"key": "Table/c", "role": "Цель 2", "hidden": True}]}}
        with self.assertRaises(ValueError):
            packet(self.data, self.guide, "en", keys=["Table/c"])
        job = packet(self.data, self.guide, "en", quest="hunt")
        answer = dict(language="en", revision=job["revision"],
                      translations={"Table/c": "Fight", "Table/d": "Hunt #2", "Table/e": "Full|Mild"})
        validate(job, answer)
        for k, bad in [("Table/c", "Fight|Combat"), ("Table/e", "Mild")]:
            with self.assertRaises(ValueError):
                validate(job, dict(answer, translations={**answer["translations"], k: bad}))
        self.data["quests"]["hunt"]["lines"][1]["hidden"] = False
        with self.assertRaises(ValueError):
            validate(packet(self.data, self.guide, "en", quest="hunt"), answer)

    def test_no_bare_dialogue(self):
        with self.assertRaises(ValueError):
            packet(self.data, self.guide, "en", keys=["Table/a"])


if __name__ == "__main__":
    unittest.main()
