"""Офлайн-пакеты для переводчика. Проверка всегда пересобирает задание из выгрузки Unity."""
import argparse
import csv
import hashlib
import json
from pathlib import Path
import re
import unicodedata
from collections import Counter

HERE = Path(__file__).resolve().parent
DEFAULT = HERE.parents[1] / "RemainsUnity/Library/LocalizationReview/context.json"
TOKENS = re.compile(r"(?<!\{)\{\d+(?:,[-+]?\d+)?(?::[^{}]+)?\}(?!\})|@lp|@\d+|#[1-5]|\[br\]|</?(?:b|i|color|size)(?:=[^>]+)?>")


def unique(pairs):
    result = {}
    for key, value in pairs:
        if key in result:
            raise ValueError("Повтор поля " + key)
        result[key] = value
    return result


def read(path):
    return json.loads(path.read_text(encoding="utf-8-sig"), object_pairs_hook=unique)


def dump(path, obj):
    with path.open("x", encoding="utf-8") as f:
        json.dump(obj, f, ensure_ascii=False, indent=2)
        f.write("\n")


def natural(key):
    return re.sub(r"\d+", lambda m: m.group().zfill(10), key)


def family(key):
    if key.startswith("Remains.UI/"):
        return key.rsplit(".", 1)[0]
    return key.rsplit("/", 1)[0]


SPEECH = re.compile(r"Remains\.Original/replic\[0\]/rep:(\w+)\[(\d+)\]/r\[(\d+)\]")


def speech_group(key):
    match = SPEECH.fullmatch(key)
    return f"{match[1]}.{match[2]}" if match else None


def check_speech(key, current, value):
    if "#" in value or "|" in value:
        pair = re.fullmatch(r"[^#|]*#([^#|]*)\|([^#|]*)#[^#|]*", value)
        if not pair or not (pair[1]+pair[2]).strip() or "@lp" in pair[1]+pair[2]:
            raise ValueError("Повреждены формы говорящего " + key)
    elif "#" in (current or ""):
        raise ValueError("Удалены формы говорящего " + key)


EFFECT = re.compile(r"Remains\.Original/eff:(\w+)\[0\]/(n|info|mess)\[0\]")
POISONING = "Remains.UI/unity/items/drunk4"


def effect_group(data, effect):
    if "afterEffects" not in data:
        raise ValueError("Для эффектов нужна новая выгрузка из Unity")
    after = data["afterEffects"]
    return after.get(effect, effect.removesuffix("_ad"))


def effect_lines(data, effect):
    rows = data["rows"]
    group = effect_group(data, effect)
    members = [name for name, post in data["afterEffects"].items() if post == group]
    members.append(group)
    if f"Remains.Original/eff:{group}_ad[0]/n[0]" in rows:
        members.append(group + "_ad")
    if effect not in members:
        raise ValueError("Неизвестный эффект " + effect)
    for name in members:
        found = False
        for field, role in (("n", "Название"), ("info", "Описание"), ("mess", "При наложении")):
            key = f"Remains.Original/eff:{name}[0]/{field}[0]"
            if key in rows:
                yield dict(key=key, role=role)
                found = True
        if not found:
            raise ValueError("Выгрузка не содержит эффект " + name)
    if group == "drunk":
        yield dict(key=POISONING, role="Четвёртая ступень")
        for stage in range(1, 5):
            yield dict(key=f"Remains.Original/pip:drunk{stage}[0]/n[0]", role="Степень опьянения")
    elif members[-1].endswith("_ad"):
        for stage in range(4):
            yield dict(key=f"Remains.Original/pip:ad{stage}[0]/n[0]", role="Степень зависимости", derived=True)


def item_lines(data, group, lang):
    if "itemTitles" not in data:
        raise ValueError("Нужна новая выгрузка из Unity со связями предметов")
    root = "Remains.Original/" + group + "[0]/"
    title = root + "n[0]"
    rows = data["rows"]
    if title not in rows or not (group.startswith(("item:", "armor:")) or
                                 re.fullmatch(r"pip:(am_[1-9]|recipe|scheme1)", group)):
        raise ValueError("Нет группы предмета " + group)
    for model, records in data["weapons"].items():
        if any(record["key"] == title for record in records):
            raise ValueError("Для заклинания используйте --weapon " + model)
    copies = []
    yield dict(key=title, role="Название", copies=copies)
    for suffix, role in (("info", "Описание"), ("mess", "Сообщение при находке")):
        key = root + suffix + "[0]"
        if key in rows:
            yield dict(key=key, role=role)
    if group.startswith("pip:am_"):
        other = root.replace("pip:am_", "pip:ammomod_")
        for suffix, role in (("n", "Полное название"), ("info", "Описание модификации")):
            yield dict(key=other + suffix + "[0]", role=role)
    for key, parts in data["itemTitles"].items():
        if title not in parts:
            continue
        def combine(tokens, code):
            result = []
            for token in tokens:
                if token.startswith("Remains."):
                    if not rows[token][code]:
                        raise ValueError("Сначала переведите часть названия " + token)
                    result.append(rows[token][code])
                else:
                    result.append(token)
            return "".join(result)
        index = parts.index(title)
        copies.append(dict(key=key, russian=rows[key]["ru"], prefix=combine(parts[:index], lang),
                           suffix=combine(parts[index + 1:], lang)))
        yield dict(key=key, role="Составное название" if len(parts) > 1 else "Из названия", derived=True)


PLACE = re.compile(r"Remains\.Original/map:(\w+)\[\d+\]/(?:n|info|help)\[0\]")


UNIT = re.compile(r"Remains\.Original/unit:(\w+)\[0\]/(n|info)\[0\]")


def unit_lines(data, unit):
    rows = data["rows"]
    title = f"Remains.Original/unit:{unit}[0]/n[0]"
    if title not in rows or not UNIT.fullmatch(title):
        raise ValueError("Нет имени в справочнике " + unit)
    yield dict(key=title, role="Название")
    info = title[:-4] + "info[0]"
    if info in rows:
        yield dict(key=info, role="Статья справочника")
    group = re.sub(r"\d+$", "", unit)
    for key in sorted(rows, key=natural):
        if (match := UNIT.fullmatch(key)) and match[2] == "n" and key != title and re.sub(r"\d+$", "", match[1]) == group:
            yield dict(key=key, role="Смежное название", derived=True)
    # Select by the speaker's key. Roles such as slaver2 can refer to distinct characters.
    examples = set()
    for scene, record in data["scenes"].items():
        for line in record["lines"]:
            if "speakerKey" not in line:
                raise ValueError("Нужна новая выгрузка с ключами говорящих")
            if line["speakerKey"] == title and line["key"] not in examples:
                examples.add(line["key"])
                yield dict(key=line["key"], role="Реплика · " + scene, derived=True)
                break


def place_lines(data, guide, place):
    if "trials" not in data:
        raise ValueError("Нужна новая выгрузка из Unity с привязками испытаний")
    rows = data["rows"]
    own = {k for k in rows if (match := PLACE.fullmatch(k)) and match[1] == place}
    title = f"Remains.Original/map:{place}[0]/n[0]"
    if title not in own:
        raise ValueError("Нет названия места " + place)
    ordered = {title: "Название"}
    trial = data["trials"].get(place)
    if trial:
        if trial["title"] != title:
            raise ValueError("Чужое название испытания " + place)
        ordered[trial["region"]] = "Регион"
        ordered[trial["goal"]] = "Цель на экране"
        if trial["hint"]:
            ordered[trial["hint"]] = "Подсказка терминала"
        if trial["clue"]:
            ordered[trial["clue"]] = "Разгадка терминала"
    for key in sorted(own - ordered.keys(), key=natural):
        ordered[key] = "Только в оригинале" if trial else "Описание или вариант названия"
    # Show dialogue and journal references without editing them outside their own packets.
    stem = guide.get("placeTerms", {}).get(place)
    if stem:
        for key, row in rows.items():
            if key.startswith("Remains.Original/txt:") and stem.casefold() in row["ru"].casefold():
                ordered[key] = "Упоминание"
    for key, role in ordered.items():
        if key not in rows:
            raise ValueError(f"Нет строки места {place} / {key}")
        yield {"key": key, "role": role, "derived": key not in own}


def weapon_lines(data, model):
    if not data.get("weapons", {}).get(model):
        raise ValueError("Нет группы оружия в выгрузке Unity " + model)
    for record in data["weapons"][model]:
        yield dict(key=record["key"], role="Название", copies=record["copies"])
        if record["info"]:
            yield dict(key=record["info"], role="Описание")
        for entry in record["copies"]:
            yield dict(key=entry["key"], role="Из названия" + entry["suffix"], derived=True)


def packet(data, guide, lang, scene=None, prefix=None, keys=None, quest=None, speech=None, weapon=None, item_id=None, effect=None, pip=None, place=None, unit=None, interaction=None):
    if data.get("schema") != 2:
        raise ValueError("Нужна новая выгрузка из Unity с общими комментариями ключей")
    rows = data["rows"]
    if lang == "ru" or lang not in data["codes"]:
        raise ValueError("Неизвестный язык перевода " + lang)
    if sum(option is not None for option in (scene, quest, prefix, keys, speech, weapon, item_id, effect, pip, place, unit, interaction)) > 1:
        raise ValueError("Выберите один способ отбора строк")
    interactions = guide.get("interactions", {})
    pip_groups = guide.get("pip", {})
    if weapon is not None or item_id is not None or effect is not None or pip is not None or place is not None or unit is not None or interaction is not None:
        if interaction is not None:
            if interaction not in interactions:
                raise ValueError("Неизвестная группа взаимодействия " + interaction + ". Варианты: " + ", ".join(interactions))
            sequence = []
            for key in interactions[interaction]["keys"]:
                if key not in rows:
                    raise ValueError("Нет строки взаимодействия " + key)
                role = ("Название" if key.startswith("Remains.Original/obj:") else
                        "Название клавиши или действия" if key.startswith("Remains.Original/key:") else
                        "Совет" if key.startswith("Remains.Original/advice[") else
                        "Сообщение" if key.startswith("Remains.Original/info:") else "Интерфейс")
                sequence.append(dict(key=key, role=role))
        elif unit is not None:
            sequence = list(unit_lines(data, unit))
        elif place is not None:
            sequence = list(place_lines(data, guide, place))
        elif pip is not None:
            if pip not in pip_groups:
                raise ValueError("Неизвестный раздел ПипБака " + pip + ". Варианты: " + ", ".join(pip_groups))
            sequence = [{"key": "Remains.Original/pip:" + key} for key in pip_groups[pip]["keys"]]
            for line in sequence:
                if line["key"] not in rows:
                    raise ValueError("Нет строки ПипБака " + line["key"])
        elif effect is not None:
            sequence = list(effect_lines(data, effect))
        else:
            sequence = list(weapon_lines(data, weapon) if weapon is not None else item_lines(data, item_id, lang))
        assigned = {line["key"] for line in sequence if not line.get("derived")}
        if len({line["key"] for line in sequence}) != len(sequence):
            raise ValueError("Повтор ключа в группе " + str(weapon or item_id or effect or pip or place or unit or interaction))
        for line in sequence:
            if not data["contexts"].get(line["key"], "").strip():
                raise ValueError("Нет контекста " + line["key"])
    elif scene or quest:
        if quest and "quests" not in data:
            raise ValueError("Для заданий нужна новая выгрузка из Unity")
        item = data["quests"][quest] if quest else data["scenes"][scene]
        sequence = ([{"key": item["title"], "role": "title"}] if item["title"] else []) + item["lines"]
        assigned = {line["key"] for line in sequence}
    else:
        if speech is not None:
            assigned = {key for key in rows if speech_group(key) == speech}
            if not assigned:
                raise ValueError("Неизвестная группа фоновых реплик " + speech)
            indices = sorted(int(SPEECH.fullmatch(key)[3]) for key in assigned)
            if indices != list(range(len(indices))):
                raise ValueError("Пропуск в группе фоновых реплик " + speech)
            for key in assigned:
                if not data["contexts"].get(key, "").strip():
                    raise ValueError("Нет контекста фоновой реплики " + key)
        else:
            if keys is not None:
                assigned = set(keys)
                if len(assigned) != len(keys) or not assigned.issubset(rows):
                    raise ValueError("Повтор или неизвестный ключ в задании")
            else:
                assigned = {key for key, row in rows.items() if
                            (key.startswith(prefix) if prefix else not (row[lang] or "").strip())}
            for key in sorted(assigned):
                match = EFFECT.fullmatch(key)
                if match:
                    raise ValueError("Для эффектов используйте --effect " + match[1])
                if key == POISONING or key.startswith("Remains.Original/pip:drunk"):
                    raise ValueError("Для опьянения используйте --effect drunk")
                group = speech_group(key)
                if group:
                    raise ValueError("Для фоновых реплик используйте --speech " + group)
        for name, item in data["scenes"].items():
            if item["title"] in assigned or any(line["key"] in assigned for line in item["lines"]):
                raise ValueError("Для реплик и заголовков используйте --scene " + name)
        for name, item in data.get("quests", {}).items():
            if item["title"] in assigned or any(line["key"] in assigned for line in item["lines"]):
                raise ValueError("Для журнала используйте --quest " + name)
        for model in data.get("weapons", {}):
            if any(line["key"] in assigned for line in weapon_lines(data, model)):
                raise ValueError("Для названий и описаний оружия используйте --weapon " + model)
        if "itemTitles" in data:
            for key in sorted(assigned):
                source = data["itemTitles"].get(key, [key])[0]
                if key in data["itemTitles"] or source.startswith(("Remains.Original/item:", "Remains.Original/armor:",
                        "Remains.Original/pip:am_", "Remains.Original/pip:ammomod_", "Remains.Original/pip:recipe[",
                        "Remains.Original/pip:scheme1[")) and "pip:ammomod_0[" not in source:
                    group = source.split("/", 1)[1].split("[")[0].replace("pip:ammomod_", "pip:am_")
                    if key in data["itemTitles"] and group.startswith("pip:"):
                        group = data["itemTitles"][key][2].split("/", 1)[1].split("[")[0]
                    raise ValueError("Для предметов используйте --item " + group)
        for key in sorted(assigned):
            if match := UNIT.fullmatch(key):
                raise ValueError("Для персонажа или существа используйте --unit " + match[1])
            if match := PLACE.fullmatch(key):
                raise ValueError("Для локации используйте --place " + match[1])
        for name, group in interactions.items():
            if assigned.intersection(group["keys"]):
                raise ValueError("Для связанных действий используйте --interaction " + name)
        for name, group in pip_groups.items():
            if any("Remains.Original/pip:" + key in assigned for key in group["keys"]):
                raise ValueError("Для экрана ПипБака используйте --pip " + name)
        families = {family(key) for key in assigned}
        sequence = [{"key": k} for k in sorted(rows, key=natural) if family(k) in families]
    if not assigned:
        raise ValueError("Нет назначенных строк")
    if len(assigned) > 100:
        counts = Counter(family(k) for k in assigned)
        raise ValueError("Выберите отдельную группу через --prefix. Группы и объёмы " + str(counts.most_common(12)))
    context = []
    for line in sequence:
        k = line["key"]
        names = line.get("speaker", {})
        context.append(dict(context=data["contexts"].get(k, ""), key=k, translate=k in assigned,
                            ru=rows[k]["ru"], current=rows[k][lang],
                            role=line.get("role"), speaker=names.get("ru"), localizedSpeaker=names.get(lang)))
        if "copies" in line:
            context[-1]["copies"] = line["copies"]
        if quest:
            context[-1]["description"] = line.get("description", False)
    text = " ".join(line["ru"] for line in context).casefold()
    terms = {}
    for k, row in rows.items():
        if not (k.startswith("Remains.Items/") and k.endswith("/name") or
                k.startswith(("Remains.Original/unit:", "Remains.Original/map:", "Remains.Original/eff:"))
                and k.endswith("/n[0]")):
            continue
        if row[lang] and len(row["ru"]) >= 4 and row["ru"].casefold() in text and k not in assigned:
            terms.setdefault(row["ru"], set()).add(row[lang])
    for identifier, stem in guide.get("placeTerms", {}).items():
        key = f"Remains.Original/map:{identifier}[0]/n[0]"
        if stem.casefold() in text and key not in assigned and key in rows and rows[key][lang]:
            terms.setdefault(rows[key]["ru"], set()).add(rows[key][lang])
    job = dict(language=lang, scene=scene, brief=guide["scenes"].get(scene, ""),
               instructions=guide["instructions"], terms={k: sorted(v) for k, v in terms.items()}, lines=context)
    if scene:
        if not job["brief"]:
            # The Unity title or opening line carries the scene introduction.
            job["brief"] = context[0]["context"]
        # A document can include reactions from another scene. The same
        # recording may also be heard live and later replayed on the PipBuck.
        repeated = {}
        for other, entry in data["scenes"].items():
            if other == scene:
                continue
            for index, line in enumerate(entry["lines"], 1):
                if line["key"] in assigned:
                    repeated.setdefault(line["key"], []).append(dict(
                        scene=other, page=index, role=line.get("role"),
                        speaker=line.get("speaker", {}).get("ru")))
        for row in context:
            if row["key"] in repeated:
                row["alsoIn"] = repeated[row["key"]]
    if quest:
        job["quest"] = quest
        job["brief"] = "Журнал заданий · " + rows[item["title"]]["ru"]
        job["steps"] = item["lines"]
    if interaction:
        group = interactions[interaction]
        job["interaction"] = interaction
        job["brief"] = group["brief"]
        for line in context:
            uses = group.get("nameUses", {}).get(line["key"], {}).get(lang)
            if uses is not None:
                line["nameUses"] = uses
                line["context"] += f" В исходном переводе {lang} сохранить упоминания @lp ({uses})."
    if unit:
        job["unit"] = unit
        job["brief"] = ("Согласуйте имя с описанием, вариантами и обращениями в диалогах. "
                        "Смежные названия и примеры реплик приведены для справки.")
    if place:
        job["place"] = place
        job["brief"] = "Согласуйте названия с картой и журналом. Строки без назначения приведены для справки."
        if trial := data["trials"].get(place):
            job["brief"] += f" Испытание. Всего целей {trial['count']}, волн {trial['waves']}. Различайте цель и подсказку."
    if pip:
        job["pip"] = pip
        job["brief"] = (pip_groups[pip]["brief"] + " Сверьте термины в соседних строках. "
                        "В подсказках @ разделяет команды, а @ с номером обозначает клавишу.")
    if effect:
        job["effect"] = effect_group(data, effect)
        job["brief"] = ("Эффект " + job["effect"] + ". Различайте действие, последействие и зависимость. "
                        "Сохраняйте номера параметров, знаки и разрывы строк. Клавиши назначает игрок.")
    if item_id:
        job["item"] = item_id
        job["brief"] = ("Предмет " + item_id + ". Сопоставьте название, описание и сообщение о находке. "
                        "Сохраните параметры. Связанные подписи, модификации и рецепты обновятся автоматически.")
    if weapon:
        job["weapon"] = weapon
        job["brief"] = ("Модель " + weapon + ". Переведите название и описание вместе. "
                        "Именной вариант переводится отдельно. Связанные названия и суффикс II "
                        "переносятся автоматически. В паре через | справа смягчённая форма.")
    if speech:
        job["speech"] = speech
        job["brief"] = ("Случайные варианты для одного события. Каждый звучит отдельно. "
                        "В #…|…# слева мужская форма говорящего, справа женская. "
                        "Сохраните @lp для имени игрока.")
    job["revision"] = hashlib.sha256(json.dumps(job, ensure_ascii=False, sort_keys=True).encode()).hexdigest()
    return job


def validate(job, answer):
    lang = job["language"]
    if answer["revision"] != job["revision"] or answer["language"] != lang:
        raise ValueError("Изменились язык, исходник, перевод или контекст. Сформируйте пакет заново.")
    expected = {line["key"]: line for line in job["lines"] if line["translate"]}
    if not isinstance(answer["translations"], dict) or set(answer["translations"]) != set(expected):
        raise ValueError("Проверьте пропущенные и лишние ключи " + str(sorted(set(expected) ^ set(answer["translations"]))))
    entries = []
    for key, line in expected.items():
        value = answer["translations"][key]
        ru = line["ru"]
        if not isinstance(value, str) or not value.strip():
            raise ValueError("Пустая строка " + key)
        if re.search("[А-Яа-яЁё]", value) and lang != "uk":
            raise ValueError("Проверьте кириллицу " + key)
        if value == ru and re.search("[А-Яа-яЁё]", ru) and not answer.get("unchangedReasons", {}).get(key, "").strip():
            raise ValueError("Нужно объяснить совпадение с русским " + key)
        slot = re.match(r"Remains\.Original/key:key(?:Weapon|Spell)(\d+)\[", key)
        if slot and re.findall(r"\d+", unicodedata.normalize("NFKC", value)) != [slot[1]]:
            raise ValueError("Изменён номер быстрой ячейки " + key)
        if "copies" in line:
            variants = value.split("|")
            if len(variants) != len((line["current"] or ru).split("|")) or not all(v.strip() for v in variants):
                raise ValueError("Изменены варианты названия " + key)
        if job.get("speech"):
            check_speech(key, line["current"], value)

        def signature(s):
            parts = s.split("|") if job["scene"] or job.get("quest") and line.get("description") else [s]
            if key == "Remains.Original/gui:infosats[0]/n[0]":
                parts = re.split(r"@(?![0-9])", s)
            if job.get("pip"):
                prefix = re.match(r"^[A-Z] ", ru)
                if prefix and not s.startswith(prefix[0]):
                    raise ValueError("Изменён код сортировки " + key)
                parts = re.split(r"@(?![0-9])", s)
            if job.get("quest") and len(parts) == 1 and "|" in s:
                raise ValueError("Недопустимый разделитель цели " + key)
            if any(not p.strip() for p in parts):
                raise ValueError("Пустой вариант " + key)
            return [Counter(token for token in TOKENS.findall(p) if not (job["scene"] or job.get("quest")) or not token.startswith("#")) for p in parts]
        required = signature(ru)
        if "nameUses" in line:
            required[0]["@lp"] = line["nameUses"]
        # Some supplied translations have their own mild version. Preserve both.
        current = (line["current"] or "").split("|")
        if (job["scene"] or job.get("quest")) and len(required) == 1 and len(current) == 2 and all(p.strip() for p in current):
            required = required * 2
        if signature(value) != required:
            raise ValueError("Изменены параметры, варианты или разметка " + key)
        table, name = key.split("/", 1)
        entry = dict(table=table, key=name, russian=ru, translations={lang: value})
        if line["current"]:
            entry["replaceExisting"] = True
        entries.append(entry)
        for copy in line.get("copies", []):
            table, name = copy["key"].split("/", 1)
            entries.append(dict(table=table, key=name, russian=copy.get("russian", ru + copy["suffix"]),
                                translations={lang: copy.get("prefix", "") + value + copy["suffix"]}, replaceExisting=True))
    return dict(schema=1, entries=entries)


def cell(text):
    text = text or ""
    return "'" + text if text.lstrip().startswith(("=", "+", "-", "@")) else text


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("language")
    parser.add_argument("output", type=Path)
    parser.add_argument("--snapshot", type=Path, default=DEFAULT)
    group = parser.add_mutually_exclusive_group()
    group.add_argument("--scene")
    group.add_argument("--quest")
    group.add_argument("--speech", help="Группа фоновых реплик, например raider.12")
    group.add_argument("--weapon", help="Модель оружия с вариантами, например mlau")
    group.add_argument("--item", help="Предмет, броня или модификатор, например item:p145, armor:ali, pip:am_1")
    group.add_argument("--effect", help="Навык, способность или состояние, например magic, selflevit, dash")
    group.add_argument("--pip", help="Раздел ПипБака, например status, shortcuts, diagnosisMana")
    group.add_argument("--interaction", help="Связанные объекты и действия, например security или mechanisms")
    group.add_argument("--unit", help="Персонаж или вид, например buch, raider2, vendor_medic")
    group.add_argument("--place", help="Локация или испытание, например raiders, lift, buttons1")
    group.add_argument("--prefix")
    group.add_argument("--keys", type=Path, help="Один полный ключ в строке")
    parser.add_argument("--answer", type=Path)
    args = parser.parse_args()
    job = packet(read(args.snapshot), read(HERE / "context-guide.json"), args.language, args.scene, args.prefix,
                 args.keys.read_text(encoding="utf-8-sig").splitlines() if args.keys else None, quest=args.quest, speech=args.speech, weapon=args.weapon, item_id=args.item, effect=args.effect, pip=args.pip, place=args.place, unit=args.unit, interaction=args.interaction)
    output = args.output.resolve()
    if any(p.casefold() == "assets" for p in output.parts):
        raise ValueError("Для проверки используйте папку вне Assets")
    if args.answer:
        dump(output, validate(job, read(args.answer)))
        print("Проверены все назначенные ключи. Для применения нужна редакторская проверка.")
        return
    output.mkdir(parents=True, exist_ok=False)
    dump(output / "brief.json", job)
    dump(output / "answer.json", dict(language=args.language, revision=job["revision"],
         translations={x["key"]: "" for x in job["lines"] if x["translate"]}, unchangedReasons={}))
    write_sheet(output / "review.csv", job)


def write_sheet(path, job):
    with path.open("x", encoding="utf-8-sig", newline="") as f:
        writer = csv.writer(f, delimiter=";")
        role = "Роль строки" if job.get("place") or job.get("unit") or job.get("interaction") else "Говорящий"
        writer.writerow(["Контекст", role, "Русский", job["language"], "Ключ", "Назначено", "Другие сцены",
                         "Группа действий" if job.get("interaction") else "Персонаж или вид" if job.get("unit") else "Локация" if job.get("place") else "Сцена"])
        for x in job["lines"]:
            speaker = "Заголовок" if x["role"] == "title" else x["speaker"] or x["role"]
            if speaker == "@lp":
                speaker = "Персонаж игрока"
            other = ", ".join(f"{r['scene']} · {r['page']} · {r['speaker'] or r['role'] or 'Без подписи'}"
                              for r in x.get("alsoIn", []))
            writer.writerow(list(map(cell, [x["context"], speaker, x["ru"], x["current"],
                x["key"], "Да" if x["translate"] else "Нет", other, job["brief"]])))


if __name__ == "__main__":
    try:
        main()
    except (ValueError, KeyError, OSError, TypeError) as error:
        raise SystemExit("Ошибка пакета перевода. " + str(error))
