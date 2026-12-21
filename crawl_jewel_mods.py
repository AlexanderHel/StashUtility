import urllib.request
import re
import json
import html
import os

urls = {
    "Sapphire": "https://poe2db.tw/us/Sapphire",
    "Ruby": "https://poe2db.tw/us/Ruby",
    "Emerald": "https://poe2db.tw/us/Emerald",
    "Diamond": "https://poe2db.tw/us/Diamond",
    "Time-Lost Sapphire": "https://poe2db.tw/us/Time-Lost_Sapphire",
    "Time-Lost Ruby": "https://poe2db.tw/us/Time-Lost_Ruby",
    "Time-Lost Emerald": "https://poe2db.tw/us/Time-Lost_Emerald",
    "Time-Lost Diamond": "https://poe2db.tw/us/Time-Lost_Diamond"
}

headers = {'User-Agent': 'Mozilla/5.0 (Windows NT 10.0; Win64; x64)'}

NEW_GAME_MOD_IDS = {
    "Clustered": "JewelFragmentSkillDamage",
    "Deepening": "JewelShadeLife",
    "Lethal": "JewelDaggerDamage",
    "Vicious": "JewelSwordDamage",
    "Trapping": "JewelTrapDamage",
    "Sadistic": "JewelImpaleExtract",
    "Shanking": "JewelImpaleMagnitude",
    "Surprising": "JewelAmbushDamage",
    "of Apocalypse": "JewelAdditionalFissure",
    "of Hurling": "JewelSandDiskDistance",
    "of Kinesis": "JewelSandDiskAreaOfEffect",
    "of Night": "JewelShadeDuration",
    "of Rearming": "JewelHazardRearm",
    "of Scavenging": "JewelTrapCooldownRecovery",
}

output_path = os.path.join(os.path.dirname(os.path.abspath(__file__)), "Data", "jewel_mod_ranges.json")

existing_by_id = {}
existing_by_mod_key = {}
if os.path.exists(output_path):
    with open(output_path, "r", encoding="utf-8") as f:
        for entry in json.load(f):
            gmid = entry.get("GameModId", "")
            if not gmid:
                continue
            existing_by_id[entry["Id"]] = gmid
            title = entry.get("Name", "").split("(")[0].strip()
            mtype = entry.get("Type", "")
            if title and mtype:
                existing_by_mod_key[(title, mtype)] = gmid
                if title.startswith("of "):
                    existing_by_mod_key[(title[3:], mtype)] = gmid
                else:
                    existing_by_mod_key[(f"of {title}", mtype)] = gmid

def resolve_game_mod_id(mod_id, name, mod_type):
    if mod_id in existing_by_id:
        return existing_by_id[mod_id]
    if (name, mod_type) in existing_by_mod_key:
        return existing_by_mod_key[(name, mod_type)]
    stripped = name[3:] if name.startswith("of ") else name
    if (stripped, mod_type) in existing_by_mod_key:
        return existing_by_mod_key[(stripped, mod_type)]
    if name in NEW_GAME_MOD_IDS:
        return NEW_GAME_MOD_IDS[name]
    return "Jewel" + re.sub(r'[^A-Za-z0-9]', '', stripped)

def clean_text(raw_html):
    text = re.sub(r'<.*?>', '', raw_html)
    text = html.unescape(text)
    return ' '.join(text.split())

def extract_modsview(content):
    idx = content.find('new ModsView(')
    if idx == -1:
        return None
    start = content.find('{', idx)
    if start == -1:
        return None
    data, _ = json.JSONDecoder().raw_decode(content, start)
    return data

all_mods = {}

for cat, url in urls.items():
    print(f"Fetching {cat} from {url}...")
    req = urllib.request.Request(url, headers=headers)
    with urllib.request.urlopen(req, timeout=20) as resp:
        content = resp.read().decode('utf-8')

    data = extract_modsview(content)
    if not data:
        raise RuntimeError(f"ModsView JSON not found for {cat}")

    normal_mods = data.get("normal", [])
    count = 0
    for m in normal_mods:
        mod_gen = str(m.get("ModGenerationTypeID", ""))
        mod_type = "Prefix" if mod_gen == "1" else ("Suffix" if mod_gen == "2" else "")
        if not mod_type:
            continue

        name = m.get("Name", "")
        raw_str = m.get("str", "")
        clean_str = clean_text(raw_str)

        if not clean_str:
            continue

        min_roll = 0.0
        max_roll = 0.0
        val_match = re.search(r'\((\d+(?:\.\d+)?)(?:<span class="ndash">—</span>|—|-)(\d+(?:\.\d+)?)\)', raw_str)
        if val_match:
            min_roll = float(val_match.group(1))
            max_roll = float(val_match.group(2))
        else:
            single_val = re.search(r'\((\d+(?:\.\d+)?)\)', raw_str)
            if single_val:
                min_roll = float(single_val.group(1))
                max_roll = min_roll

        mod_id = f"Jewel_{cat}_{name}_{mod_type}".replace(" ", "_")
        if mod_id not in all_mods:
            all_mods[mod_id] = {
                "Id": mod_id,
                "Name": f"{name} ({mod_type}): {clean_str}",
                "Type": mod_type,
                "Category": cat,
                "MinRoll": min_roll,
                "MaxRoll": max_roll,
                "GameModId": resolve_game_mod_id(mod_id, name, mod_type)
            }
            count += 1

    print(f"Found {count} base mods for {cat}.")

print(f"Total unique jewel mods scraped: {len(all_mods)}")

with open(output_path, "w", encoding="utf-8") as f:
    json.dump(list(all_mods.values()), f, indent=2, ensure_ascii=False)

print(f"Saved to {output_path}")
