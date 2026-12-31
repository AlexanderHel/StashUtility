import html
import json
import os
import re
import urllib.request

HEADERS = {'User-Agent': 'Mozilla/5.0 (Windows NT 10.0; Win64; x64)'}

CATEGORIES = [
    {
        'key': 'Rings',
        'url': 'https://poe2db.tw/us/Rings',
        'domain': 'item',
        'spawn_tags': {'ring'},
    },
    {
        'key': 'Amulets',
        'url': 'https://poe2db.tw/us/Amulets',
        'domain': 'item',
        'spawn_tags': {'amulet'},
    },
    {
        'key': 'Belts',
        'url': 'https://poe2db.tw/us/Belts',
        'domain': 'item',
        'spawn_tags': {'belt'},
    },
    {
        'key': 'Amphora Relic',
        'url': 'https://poe2db.tw/us/Amphora_Relic',
        'domain': 'sanctum_relic',
        'spawn_tags': {'medium_sanctum_relic'},
    },
    {
        'key': 'Vase Relic',
        'url': 'https://poe2db.tw/us/Vase_Relic',
        'domain': 'sanctum_relic',
        'spawn_tags': {'large_sanctum_relic'},
    },
    {
        'key': 'Seal Relic',
        'url': 'https://poe2db.tw/us/Seal_Relic',
        'domain': 'sanctum_relic',
        'spawn_tags': {'small_sanctum_relic'},
    },
    {
        'key': 'Tapestry Relic',
        'url': 'https://poe2db.tw/us/Tapestry_Relic',
        'domain': 'sanctum_relic',
        'spawn_tags': {'medium_sanctum_relic'},
    },
]

SECTIONS = [
    ('normal', 'Base', ''),
    ('breach_minion', 'Genesis Minion', '[Genesis Minion]'),
    ('breach_caster', 'Genesis Caster', '[Genesis Caster]'),
    ('breach_otherworldly', 'Otherworldly', '[Otherworldly]'),
    ('desecrated', 'Desecrated', '[Desecrated]'),
    ('bloodmark', 'Bloodmark', '[Bloodmark]'),
    ('essence', 'Essence', '[Essence]'),
    ('perfect_essence', 'Perfect Essence', '[Perfect Essence]'),
]

REPOE_MODS_URL = 'https://repoe-fork.github.io/poe2/mods.min.json'
OUTPUT_PATH = os.path.join(
    os.path.dirname(os.path.abspath(__file__)), 'Data', 'item_mod_tiers.json'
)

RANGE_PATTERN = re.compile(
    r'\(\s*([+-]?\d+(?:\.\d+)?)\s*(?:—|–|-)\s*([+-]?\d+(?:\.\d+)?)\s*\)'
    r'|\(\s*([+-]?\d+(?:\.\d+)?)\s*\)'
)


def clean_text(raw_html: str) -> str:
    if not raw_html:
        return ''
    text = re.sub(r'<.*?>', '', raw_html)
    text = html.unescape(text)
    return ' '.join(text.split())


def extract_modsview(content: str):
    idx = content.find('new ModsView(')
    if idx == -1:
        return None
    start = content.find('{', idx)
    if start == -1:
        return None
    data, _ = json.JSONDecoder().raw_decode(content, start)
    return data


def parse_template_and_range(clean_str: str):
    ranges = []
    max_num = 0.0

    def repl(match):
        nonlocal max_num
        if match.group(1) is not None and match.group(2) is not None:
            a, b = match.group(1), match.group(2)
            ranges.append(f'{a}-{b}')
            try:
                max_num = max(max_num, abs(float(a)), abs(float(b)))
            except ValueError:
                pass
        else:
            a = match.group(3)
            ranges.append(a)
            try:
                max_num = max(max_num, abs(float(a)))
            except ValueError:
                pass
        return '#'

    template = RANGE_PATTERN.sub(repl, clean_str)
    template = ' '.join(template.split())

    if not ranges:
        # Try standalone numbers if no parenthesized ranges exist
        nums = re.findall(r'[+-]?\d+(?:\.\d+)?', clean_str)
        if nums:
            try:
                max_num = max(abs(float(n)) for n in nums)
            except ValueError:
                pass
            range_text = ' to '.join(nums)
        else:
            range_text = ''
    else:
        range_text = ' to '.join(ranges)

    return template, range_text, max_num


def build_repoe_index():
    print(f'Downloading RePoE mods from {REPOE_MODS_URL}...')
    req = urllib.request.Request(REPOE_MODS_URL, headers=HEADERS)
    repoe = json.loads(urllib.request.urlopen(req, timeout=30).read().decode('utf-8'))
    print(f'Loaded {len(repoe)} RePoE mods.')

    by_full = {}
    by_no_lvl = {}
    by_fam_gen_lvl = {}
    for mid, m in repoe.items():
        gen = (
            '1'
            if m.get('generation_type') == 'prefix'
            else ('2' if m.get('generation_type') == 'suffix' else '')
        )
        if not gen:
            continue
        fam = tuple(m.get('groups', []))
        nm = m.get('name', '')
        lvl = str(m.get('required_level', 0))
        by_full.setdefault((fam, nm, gen, lvl), []).append((mid, m))
        by_no_lvl.setdefault((fam, nm, gen), []).append((mid, m))
        by_fam_gen_lvl.setdefault((fam, gen, lvl), []).append((mid, m))
    return by_full, by_no_lvl, by_fam_gen_lvl


def resolve_game_mod_ids(by_full, by_no_lvl, by_fam_gen_lvl, fam, name, gen, lvl, expected_domain, spawn_tags):
    candidates = (
        by_full.get((fam, name, gen, lvl))
        or by_no_lvl.get((fam, name, gen))
        or by_fam_gen_lvl.get((fam, gen, lvl))
        or []
    )
    if not candidates:
        return []

    domain_filtered = [
        (mid, m)
        for mid, m in candidates
        if m.get('domain') == expected_domain
        or (expected_domain == 'sanctum_relic' and 'sanctum' in str(m.get('domain', '')))
    ]
    if domain_filtered:
        candidates = domain_filtered

    tag_filtered = []
    for mid, m in candidates:
        weights = m.get('spawn_weights') or []
        if any(
            w.get('tag') in spawn_tags and w.get('weight', 0) > 0
            for w in weights
        ):
            tag_filtered.append((mid, m))

    if tag_filtered:
        candidates = tag_filtered

    return [mid for mid, _ in candidates]


def sanitize_id(text: str) -> str:
    return re.sub(r'[^A-Za-z0-9]+', '_', text).strip('_')


def main():
    by_full, by_no_lvl, by_fam_gen_lvl = build_repoe_index()
    output = {}

    for cat in CATEGORIES:
        cat_key = cat['key']
        url = cat['url']
        print(f'Fetching {cat_key} from {url}...')
        req = urllib.request.Request(url, headers=HEADERS)
        content = urllib.request.urlopen(req, timeout=25).read().decode('utf-8')
        data = extract_modsview(content)
        if not data:
            raise RuntimeError(f'ModsView JSON not found for {cat_key}')

        grouped = {}
        total_entries = 0
        matched_entries = 0

        for section_key, source_name, source_tag in SECTIONS:
            entries = data.get(section_key, [])
            if not entries:
                continue

            for m in entries:
                gen = str(m.get('ModGenerationTypeID', ''))
                if gen not in ('1', '2'):
                    continue
                affix = 'Prefix' if gen == '1' else 'Suffix'

                clean_str = clean_text(m.get('str', ''))
                if not clean_str:
                    continue

                raw_name = m.get('Name', '')
                clean_name = clean_text(raw_name)
                fam_list = m.get('ModFamilyList') or []
                fam_tuple = tuple(fam_list)
                lvl_str = str(m.get('Level', '0'))
                try:
                    lvl_int = int(lvl_str)
                except ValueError:
                    lvl_int = 0

                template, range_text, max_num = parse_template_and_range(clean_str)
                game_mod_ids = resolve_game_mod_ids(
                    by_full,
                    by_no_lvl,
                    by_fam_gen_lvl,
                    fam_tuple,
                    clean_name,
                    gen,
                    lvl_str,
                    cat['domain'],
                    cat['spawn_tags'],
                )

                total_entries += 1
                if game_mod_ids:
                    matched_entries += 1

                group_key = (source_name, affix, fam_tuple, template)
                if group_key not in grouped:
                    grouped[group_key] = {
                        'Category': cat_key,
                        'Affix': affix,
                        'Source': source_name,
                        'SourceTag': source_tag,
                        'Family': ','.join(fam_list),
                        'Template': template,
                        '_tiers': [],
                    }

                grouped[group_key]['_tiers'].append(
                    {
                        'Level': lvl_int,
                        'Name': clean_name,
                        'RangeText': range_text,
                        'GameModIds': game_mod_ids,
                        '_max_num': max_num,
                    }
                )

        # Build sorted groups and assign deterministic IDs + tier numbers
        cat_groups = []
        used_ids = set()
        sorted_group_items = sorted(
            grouped.values(),
            key=lambda g: (g['Affix'], g['Source'], g['Template'].lower()),
        )

        for idx, g in enumerate(sorted_group_items, start=1):
            tiers = g.pop('_tiers')
            # Sort highest level / highest roll first -> Tier 1 is best
            tiers.sort(key=lambda t: (t['Level'], t['_max_num']), reverse=True)

            # Deduplicate identical (Level, Name, RangeText) if any
            dedup_tiers = []
            seen_tier_keys = set()
            for t in tiers:
                t.pop('_max_num', None)
                tkey = (t['Level'], t['Name'], t['RangeText'])
                if tkey in seen_tier_keys:
                    # Merge any GameModIds
                    for existing in dedup_tiers:
                        if (existing['Level'], existing['Name'], existing['RangeText']) == tkey:
                            for gid in t['GameModIds']:
                                if gid not in existing['GameModIds']:
                                    existing['GameModIds'].append(gid)
                            break
                    continue
                seen_tier_keys.add(tkey)
                dedup_tiers.append(t)

            for tier_num, t in enumerate(dedup_tiers, start=1):
                t['Tier'] = tier_num

            fam_part = sanitize_id(g['Family']) or 'Mod'
            base_id = f"{sanitize_id(cat_key)}_{sanitize_id(g['Source'])}_{g['Affix']}_{fam_part}"
            gid = base_id
            suffix = 2
            while gid in used_ids:
                gid = f'{base_id}_{suffix}'
                suffix += 1
            used_ids.add(gid)

            cat_groups.append(
                {
                    'Id': gid,
                    'Category': g['Category'],
                    'Affix': g['Affix'],
                    'Source': g['Source'],
                    'SourceTag': g['SourceTag'],
                    'Family': g['Family'],
                    'Template': g['Template'],
                    'Tiers': [
                        {
                            'Tier': t['Tier'],
                            'Level': t['Level'],
                            'Name': t['Name'],
                            'RangeText': t['RangeText'],
                            'GameModIds': t['GameModIds'],
                        }
                        for t in dedup_tiers
                    ],
                }
            )

        output[cat_key] = cat_groups
        pct = 100.0 * matched_entries / max(1, total_entries)
        print(
            f'  {cat_key}: {len(cat_groups)} mod groups, {total_entries} tiers, '
            f'RePoE matched {matched_entries}/{total_entries} ({pct:.1f}%)'
        )

    os.makedirs(os.path.dirname(OUTPUT_PATH), exist_ok=True)
    with open(OUTPUT_PATH, 'w', encoding='utf-8') as f:
        json.dump(output, f, indent=2, ensure_ascii=False)
    print(f'Saved to {OUTPUT_PATH}')


if __name__ == '__main__':
    main()
