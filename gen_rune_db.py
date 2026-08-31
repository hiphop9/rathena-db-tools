#!/usr/bin/env python3
"""
Rune DB Generator for rAthena
-------------------------------
루아 파일에서 rune_db.yml 과 runebook_db.yml 을 자동 생성합니다.

필요한 루아 파일 (--lua-dir, 기본값: run/):
  - runesystemid.lub
  - runeset_info.lub
  - runeset_reward.lub
  - runeSystem_table.lub
  - rune_info.lub

사용법:
  python tools/gen_rune_db.py
  python tools/gen_rune_db.py --lua-dir C:/path/to/run --db-dir C:/path/to/db

주의:
  - rune_db.yml 의 Scripts 섹션은 루아 파일에 없으므로,
    기존 rune_db.yml 이 있으면 Scripts 를 그대로 보존합니다.
  - 새로 추가된 세트에는 Scripts 가 없으므로 직접 추가해야 합니다.
  - runedecomposition_db.yml 은 내용이 거의 변하지 않으므로
    파일이 없을 때만 기본값으로 생성합니다.
"""

import re
import sys
import argparse
from pathlib import Path

# ─────────────────────────────────────────────────────────────────────
# 기본 경로 설정
# ─────────────────────────────────────────────────────────────────────
SCRIPT_DIR = Path(__file__).resolve().parent
BASE_DIR = SCRIPT_DIR.parent
DEFAULT_LUA_DIR = BASE_DIR / "run"
DEFAULT_DB_DIR = BASE_DIR / "db"

# ─────────────────────────────────────────────────────────────────────
# 루아 파싱 유틸리티
# ─────────────────────────────────────────────────────────────────────

def read_lua(path):
    """루아 파일을 읽고 -- 주석을 제거합니다."""
    with open(path, encoding='utf-8', errors='replace') as f:
        text = f.read()
    text = re.sub(r'--[^\n]*', ' ', text)
    return text


def extract_braces(text, start):
    """`start` 위치의 '{' 에서 짝이 맞는 '}' 까지 문자열을 반환합니다."""
    if text[start] != '{':
        raise ValueError(f"Expected '{{' at {start}, got {text[start]!r}")
    depth = 0
    for i in range(start, len(text)):
        c = text[i]
        if c == '{':
            depth += 1
        elif c == '}':
            depth -= 1
            if depth == 0:
                return text[start:i + 1]
    raise ValueError(f"Unmatched brace starting at {start}")


def find_assignment(text, name):
    """'name = {' 에서 '{' 의 인덱스를 반환합니다. 없으면 -1."""
    m = re.search(rf'\b{re.escape(name)}\s*=\s*\{{', text)
    return (m.end() - 1) if m else -1


def parse_flat_kv(text, name):
    """NAME = { KEY = INT, ... } 형식을 {str: int} 딕셔너리로 파싱합니다."""
    i = find_assignment(text, name)
    if i < 0:
        return {}
    body = extract_braces(text, i)
    return {m.group(1): int(m.group(2))
            for m in re.finditer(r'(\w+)\s*=\s*(\d+)', body)}


def resolve(text, *tables):
    """TABLE.KEY 를 숫자 값으로 치환합니다."""
    for tname, tbl in tables:
        for key, val in tbl.items():
            text = text.replace(f'{tname}.{key}', str(val))
    return text


def parse_field_list(body, field):
    """RuneSet_SlotList = { v, v, ... } 형식을 [int] 로 파싱합니다."""
    m = re.search(rf'\b{re.escape(field)}\s*=\s*\{{([^}}]*)\}}', body)
    if not m:
        return []
    return [int(x) for x in re.findall(r'\d+', m.group(1))]


def parse_field_int(body, field):
    m = re.search(rf'\b{re.escape(field)}\s*=\s*(\d+)', body)
    return int(m.group(1)) if m else None


def parse_field_str(body, field):
    m = re.search(rf'\b{re.escape(field)}\s*=\s*"([^"]*)"', body)
    return m.group(1) if m else None


# ─────────────────────────────────────────────────────────────────────
# 루아 파일별 파서
# ─────────────────────────────────────────────────────────────────────

def parse_id_tables(lua_dir):
    """runesystemid.lub 에서 ID 테이블을 파싱합니다."""
    text = read_lua(lua_dir / 'runesystemid.lub')
    tag    = parse_flat_kv(text, 'RUNETAGIDTBL')
    setid  = parse_flat_kv(text, 'RUNESETIDTBL')
    runeid = parse_flat_kv(text, 'RUNEIDTBL')
    return {
        'tag':      tag,
        'setid':    setid,
        'runeid':   runeid,
        'r_tag':    {v: k for k, v in tag.items()},
        'r_setid':  {v: k for k, v in setid.items()},
        'r_runeid': {v: k for k, v in runeid.items()},
    }


def parse_grade_table_inner(outer, name):
    """GradeTable 또는 GradeTable_Fail 을 파싱합니다. → {int: [int×15]}"""
    i = find_assignment(outer, name)
    if i < 0:
        return {}
    tbl_body = extract_braces(outer, i)
    result = {}
    pos = 1
    while pos < len(tbl_body):
        m = re.search(r'\[(\d+)\]\s*=\s*\{', tbl_body[pos:])
        if not m:
            break
        key = int(m.group(1))
        bs = pos + m.end() - 1
        inner = extract_braces(tbl_body, bs)
        result[key] = [int(x) for x in re.findall(r'\d+', inner[1:-1])]
        pos = bs + len(inner)
    return result


def parse_runeset_info(lua_dir, ids):
    """runeset_info.lub 를 파싱합니다."""
    text = read_lua(lua_dir / 'runeset_info.lub')
    text = resolve(text,
        ('RUNETAGIDTBL', ids['tag']),
        ('RUNESETIDTBL', ids['setid']),
        ('RUNEIDTBL',    ids['runeid']),
    )

    grade_tbl      = parse_grade_table_inner(text, 'GradeTable')
    grade_tbl_fail = parse_grade_table_inner(text, 'GradeTable_Fail')

    info = {}
    i = find_assignment(text, 'RuneSettbl_info')
    if i < 0:
        return info, grade_tbl, grade_tbl_fail
    outer = extract_braces(text, i)

    pos = 1
    while pos < len(outer):
        tm = re.search(r'\[(\d+)\]\s*=\s*\{', outer[pos:])
        if not tm:
            break
        tag_id = int(tm.group(1))
        tb = pos + tm.end() - 1
        tag_body = extract_braces(outer, tb)
        info[tag_id] = {}

        spos = 1
        while spos < len(tag_body):
            sm = re.search(r'\[(\d+)\]\s*=\s*\{', tag_body[spos:])
            if not sm:
                break
            set_id = int(sm.group(1))
            sb = spos + sm.end() - 1
            set_body = extract_braces(tag_body, sb)
            info[tag_id][set_id] = {
                'res':          parse_field_str(set_body,  'RuneSetRes'),
                'active':       parse_field_int(set_body,  'RuneSetActiveList'),
                'slot_list':    parse_field_list(set_body, 'RuneSet_SlotList'),
                'upgrade_list': parse_field_list(set_body, 'RuneSet_UpGradeList'),
                'pct':          parse_field_int(set_body,  'RuneSet_UpGrade_Percentage_table'),
                'pct_fail':     parse_field_int(set_body,  'RuneSet_UpGrade_Percentage_table_Fail'),
            }
            spos = sb + len(set_body)

        pos = tb + len(tag_body)

    return info, grade_tbl, grade_tbl_fail


def parse_rewards(lua_dir, ids):
    """runeset_reward.lub 를 파싱합니다. → {tag_id: {set_id: [item_id×7]}}"""
    text = read_lua(lua_dir / 'runeset_reward.lub')
    text = resolve(text,
        ('RUNETAGIDTBL', ids['tag']),
        ('RUNESETIDTBL', ids['setid']),
    )

    rewards = {}
    i = find_assignment(text, 'RuneSettbl_Reward')
    if i < 0:
        return rewards
    outer = extract_braces(text, i)

    pos = 1
    while pos < len(outer):
        tm = re.search(r'\[(\d+)\]\s*=\s*\{', outer[pos:])
        if not tm:
            break
        tag_id = int(tm.group(1))
        tb = pos + tm.end() - 1
        tag_body = extract_braces(outer, tb)
        rewards[tag_id] = {}

        spos = 1
        while spos < len(tag_body):
            # [set_id] = { v, v, v, v, v, v, v }  ← 값이 7개, 중첩 없음
            sm = re.search(r'\[(\d+)\]\s*=\s*\{([^{}]*)\}', tag_body[spos:])
            if not sm:
                break
            set_id = int(sm.group(1))
            vals = [int(x) for x in re.findall(r'\d+', sm.group(2))]
            rewards[tag_id][set_id] = vals
            spos += sm.end()

        pos = tb + len(tag_body)

    return rewards


def parse_item_list(lua_dir):
    """runeSystem_table.lub 를 파싱합니다. → {idx: [(item_id, amount), ...]}"""
    text = read_lua(lua_dir / 'runeSystem_table.lub')
    i = find_assignment(text, 'RuneTable_itemList')
    if i < 0:
        return {}
    outer = extract_braces(text, i)

    result = {}
    pos = 1
    while pos < len(outer):
        km = re.search(r'\[(\d+)\]\s*=\s*\{', outer[pos:])
        if not km:
            break
        key = int(km.group(1))
        kb = pos + km.end() - 1
        group = extract_braces(outer, kb)
        pairs = [(int(m.group(1)), int(m.group(2)))
                 for m in re.finditer(r'\{\s*(\d+)\s*,\s*(\d+)\s*\}', group)]
        result[key] = pairs
        pos = kb + len(group)

    return result


def parse_rune_info(lua_dir, ids):
    """rune_info.lub 를 파싱합니다. → {tag_id: {rune_id: {res, active}}}"""
    text = read_lua(lua_dir / 'rune_info.lub')
    text = resolve(text,
        ('RUNETAGIDTBL', ids['tag']),
        ('RUNEIDTBL',    ids['runeid']),
    )

    info = {}
    i = find_assignment(text, 'Runetbl_info')
    if i < 0:
        return info
    outer = extract_braces(text, i)

    pos = 1
    while pos < len(outer):
        tm = re.search(r'\[(\d+)\]\s*=\s*\{', outer[pos:])
        if not tm:
            break
        tag_id = int(tm.group(1))
        tb = pos + tm.end() - 1
        tag_body = extract_braces(outer, tb)
        info[tag_id] = {}

        spos = 1
        while spos < len(tag_body):
            rm = re.search(r'\[(\d+)\]\s*=\s*\{', tag_body[spos:])
            if not rm:
                break
            rune_id = int(rm.group(1))
            rb = spos + rm.end() - 1
            rune_body = extract_braces(tag_body, rb)
            info[tag_id][rune_id] = {
                'res':    parse_field_str(rune_body, 'Rune_Res'),
                'active': parse_field_int(rune_body, 'Rune_ActiveList'),
            }
            spos = rb + len(rune_body)

        pos = tb + len(tag_body)

    return info


# ─────────────────────────────────────────────────────────────────────
# item_db: 아이템 ID → AegisName 맵 생성
# ─────────────────────────────────────────────────────────────────────

def build_item_map(db_dir):
    """item_db*.yml 파일에서 {item_id: aegis_name} 맵을 구성합니다."""
    item_map = {}
    for yml in sorted((db_dir / 're').glob('item_db*.yml')):
        with open(yml, encoding='utf-8', errors='replace') as f:
            text = f.read()
        # Id: N 다음 줄에 AegisName: NAME 패턴
        for m in re.finditer(
            r'^\s*-?\s*Id:\s*(\d+)\s*\n\s+AegisName:\s*(\S+)',
            text, re.MULTILINE
        ):
            item_map[int(m.group(1))] = m.group(2)
    return item_map


def iname(item_id, item_map):
    """아이템 ID를 AegisName 으로 변환합니다. 0이면 None."""
    if item_id == 0:
        return None
    return item_map.get(item_id, f'UNKNOWN_{item_id}')


# ─────────────────────────────────────────────────────────────────────
# 기존 rune_db.yml 에서 Scripts 보존
# ─────────────────────────────────────────────────────────────────────

def extract_scripts(rune_db_path):
    """기존 rune_db.yml 에서 {set_id: scripts_yaml_text} 를 추출합니다."""
    if not rune_db_path.exists():
        return {}

    with open(rune_db_path, encoding='utf-8') as f:
        content = f.read()

    scripts = {}
    # 세트 시작 위치 수집 (6칸 들여쓰기)
    set_starts = list(re.finditer(r'^      - Id: (\d+)', content, re.MULTILINE))

    for idx, m in enumerate(set_starts):
        set_id = int(m.group(1))
        start = m.start()
        end = set_starts[idx + 1].start() if idx + 1 < len(set_starts) else len(content)
        block = content[start:end]

        # Scripts 섹션 추출 (8칸 들여쓰기, 다음 8칸 키워드가 나올 때까지)
        sm = re.search(
            r'(^        Scripts:\n(?:(?!^        \S)[\s\S])*)',
            block,
            re.MULTILINE
        )
        if sm:
            scripts[set_id] = sm.group(1)

    return scripts


# ─────────────────────────────────────────────────────────────────────
# YAML 헤더 템플릿
# ─────────────────────────────────────────────────────────────────────

RUNE_DB_HEADER = """\
# This file is a part of Shakto.
#   Copyright(C) 2023 Shakto Script
#   https://ronovelty.com/
#
###########################################################################
# Rune Database
###########################################################################
# - Id                         Client side LUB index. (RUNETAGIDTBL in runesystemid.lub)
#   Name:                      Name of rune tag.
#   Set:                       Liste of set per tag
#     - Id                     Id of set (RUNESETIDTBL in runesystemid.lub)
#       Name                   Name of set on client side
#       Books                  Liste of book related to this set for the effect
#          - Slot              Slot number of the book on client side
#            Name              Name of the book declared in runebook_db
#       Activation             Activation materials to activate the set
#          - Material          Materials name
#            Amount            Amount
#       Reward                 Feward from  runeset_reward.lub
#          - Slot              Slot number of the reward on client side
#            Name              Name of item as reward
#       Scripts                Script effect when a number of book is activated
#          - Amount            Amount of book activted needed to have following effect script
#            Script            Script effect
#       Upgrades               Upgrades infos to upgrade a set
#          - Grade             Upgrade number to reach
#            Chance            Chance to upgrade
#            ChancePerFail     Up the fail chance to upgrade per fail
#              - Material      Materials name
#                Amount        Amount
###########################################################################

Header:
  Type: RUNE_DB
  Version: 1

Body:"""

RUNEBOOK_DB_HEADER = """\
# This file is a part of Shakto.
#   Copyright(C) 2023 Shakto Script
#   https://ronovelty.com/
#
###########################################################################
# Rune Book Database
###########################################################################
# - Id                         Client side LUB index. (RUNEIDTBL in runesystemid.lub)
#   Name:                      Name of rune book.
#   Materials:                 Materials needed to activate a rune book
#     - Material               Name of the item
#       Amount                 Quantity
###########################################################################

Header:
  Type: RUNEBOOK_DB
  Version: 1

Body:"""

RUNEDECOMPO_DB_CONTENT = """\
# This file is a part of Shakto.
#   Copyright(C) 2023 Shakto Script
#   https://ronovelty.com/
#
###########################################################################
# Rune Decomposition Database
###########################################################################
# - Id                         Client side LUB index. (itemDecomType_tbl in itemDecom.lub)
#   Materials:                 Rune provided when an item is decomposed
#     - Material               Name of the item
#       Amountmin              Min amount provided
#       Amountmax              Max amount provided
#       Chance                 Chance of having the item
###########################################################################

Header:
  Type: RUNE_DECOMPO_DB
  Version: 1

Body:
  - Id: 1
    Materials:
      - Material: Imperfect_Rune
        Amountmin: 1
        Amountmax: 3
        Chance: 100000
  - Id: 2
    Materials:
      - Material: Imperfect_Rune
        Amountmin: 33
        Amountmax: 99
        Chance: 100000
      - Material: Perfect_Rune
        Amountmin: 1
        Amountmax: 1
        Chance: 25000
  - Id: 3
    Materials:
      - Material: Imperfect_Rune
        Amountmin: 8
        Amountmax: 12
        Chance: 100000
      - Material: Perfect_Rune
        Amountmin: 1
        Amountmax: 1
        Chance: 1000
  - Id: 4
    Materials:
      - Material: Imperfect_Rune
        Amountmin: 250
        Amountmax: 375
        Chance: 100000
      - Material: Perfect_Rune
        Amountmin: 3
        Amountmax: 5
        Chance: 100000
  - Id: 5
    Materials:
      - Material: Imperfect_Rune
        Amountmin: 1
        Amountmax: 2
  - Id: 6
    Materials:
      - Material: Imperfect_Rune
        Amountmin: 33
        Amountmax: 66
        Chance: 100000
      - Material: Perfect_Rune
        Amountmin: 1
        Amountmax: 1
        Chance: 5000
  - Id: 11
    Materials:
      - Material: Perfect_Rune
        Amountmin: 1
        Amountmax: 1
        Chance: 100000
  - Id: 12
    Materials:
      - Material: Perfect_Rune
        Amountmin: 30
        Amountmax: 30
        Chance: 100000
  - Id: 13
    Materials:
      - Material: Imperfect_Rune
        Amountmin: 6
        Amountmax: 10
        Chance: 100000
      - Material: Perfect_Rune
        Amountmin: 1
        Amountmax: 1
        Chance: 25000
  - Id: 14
    Materials:
      - Material: Imperfect_Rune
        Amountmin: 200
        Amountmax: 330
        Chance: 100000
      - Material: Perfect_Rune
        Amountmin: 7
        Amountmax: 30
        Chance: 100000
"""


# ─────────────────────────────────────────────────────────────────────
# YAML 출력
# ─────────────────────────────────────────────────────────────────────

def write_rune_db(path, ids, set_info, grade_tbl, grade_tbl_fail,
                   rewards, item_list, item_map, existing_scripts):
    out = [RUNE_DB_HEADER]

    for tag_id in sorted(ids['tag'].values()):
        if tag_id not in set_info or not set_info[tag_id]:
            continue

        tag_name = ids['r_tag'].get(tag_id, f'TAG{tag_id}')
        out.append(f'  - Id: {tag_id}')
        out.append(f'    Name: {tag_name}')
        out.append(f'    Set:')

        for set_id in sorted(set_info[tag_id]):
            s = set_info[tag_id][set_id]
            name = s['res'] or ids['r_setid'].get(set_id, f'Set{set_id}')
            out.append(f'      - Id: {set_id}')
            out.append(f'        Name: {name}')

            # Books
            books = [(i, v) for i, v in enumerate(s['slot_list']) if v != 0]
            if books:
                out.append(f'        Books:')
                for slot_idx, rune_id in books:
                    rname = ids['r_runeid'].get(rune_id, f'Rune{rune_id}')
                    out.append(f'          - Slot: {slot_idx}')
                    out.append(f'            Name: {rname}')

            # Activation
            act = s['active']
            if act and act in item_list:
                out.append(f'        Activation:')
                for iid, amt in item_list[act]:
                    n = iname(iid, item_map)
                    if n:
                        out.append(f'          - Material: {n}')
                        out.append(f'            Amount: {amt}')

            # Reward
            set_rew = rewards.get(tag_id, {}).get(set_id, [])
            rew_entries = [(i + 1, iid) for i, iid in enumerate(set_rew) if iid != 0]
            if rew_entries:
                out.append(f'        Reward:')
                for slot, iid in rew_entries:
                    n = iname(iid, item_map)
                    if n:
                        out.append(f'          - Slot: {slot}')
                        out.append(f'            Name: {n}')

            # Scripts — 기존 파일에서 보존
            if set_id in existing_scripts:
                out.append(existing_scripts[set_id].rstrip())

            # Upgrades
            ulist = s['upgrade_list']
            pct   = s['pct'] or 1
            pfail = s['pct_fail'] or 1
            chances      = grade_tbl.get(pct, [])
            fail_chances = grade_tbl_fail.get(pfail, [])

            if ulist:
                out.append(f'        Upgrades:')
                for grade, mat_idx in enumerate(ulist):
                    chance  = chances[grade]      if grade < len(chances)      else 0
                    fchance = fail_chances[grade]  if grade < len(fail_chances) else 0
                    out.append(f'          - Grade: {grade}')
                    out.append(f'            Chance: {chance}')
                    out.append(f'            ChancePerFail: {fchance}')
                    if mat_idx in item_list:
                        out.append(f'            Materials:')
                        for iid, amt in item_list[mat_idx]:
                            n = iname(iid, item_map)
                            if n:
                                out.append(f'              - Material: {n}')
                                out.append(f'                Amount: {amt}')

    with open(path, 'w', encoding='utf-8', newline='\n') as f:
        f.write('\n'.join(out) + '\n')
    print(f'  → {path}')


def write_runebook_db(path, ids, rune_info, item_list, item_map):
    out = [RUNEBOOK_DB_HEADER]

    # 모든 룬을 ID 순으로 정렬
    all_runes = []
    for tag_runes in rune_info.values():
        for rune_id, info in tag_runes.items():
            all_runes.append((rune_id, info))
    all_runes.sort(key=lambda x: x[0])

    for rune_id, info in all_runes:
        name = info['res'] or ids['r_runeid'].get(rune_id, f'Rune{rune_id}')
        out.append(f'  - Id: {rune_id}')
        out.append(f'    Name: {name}')
        act = info['active']
        if act and act in item_list:
            out.append(f'    Materials:')
            for iid, amt in item_list[act]:
                n = iname(iid, item_map)
                if n:
                    out.append(f'      - Material: {n}')
                    out.append(f'        Amount: {amt}')

    with open(path, 'w', encoding='utf-8', newline='\n') as f:
        f.write('\n'.join(out) + '\n')
    print(f'  → {path}')


def write_runedecompo_db(path):
    """파일이 없을 때만 기본 내용으로 생성합니다."""
    if path.exists():
        print(f'  → {path} (기존 파일 유지)')
        return
    with open(path, 'w', encoding='utf-8', newline='\n') as f:
        f.write(RUNEDECOMPO_DB_CONTENT)
    print(f'  → {path} (새로 생성)')


# ─────────────────────────────────────────────────────────────────────
# 메인
# ─────────────────────────────────────────────────────────────────────

def main():
    ap = argparse.ArgumentParser(
        description='루아 파일에서 rune_db.yml, runebook_db.yml 을 자동 생성합니다.',
        formatter_class=argparse.RawDescriptionHelpFormatter,
        epilog=__doc__
    )
    ap.add_argument('--lua-dir', type=Path, default=DEFAULT_LUA_DIR,
                    help=f'루아 파일 디렉토리 (기본값: {DEFAULT_LUA_DIR})')
    ap.add_argument('--db-dir',  type=Path, default=DEFAULT_DB_DIR,
                    help=f'출력 DB 디렉토리 (기본값: {DEFAULT_DB_DIR})')
    args = ap.parse_args()

    lua_dir = args.lua_dir
    db_dir  = args.db_dir

    if not lua_dir.exists():
        print(f'오류: 루아 디렉토리를 찾을 수 없습니다: {lua_dir}', file=sys.stderr)
        sys.exit(1)
    if not db_dir.exists():
        print(f'오류: DB 디렉토리를 찾을 수 없습니다: {db_dir}', file=sys.stderr)
        sys.exit(1)

    print(f'루아 디렉토리 : {lua_dir}')
    print(f'DB 디렉토리  : {db_dir}')
    print()

    print('[1/6] runesystemid.lub 파싱...')
    ids = parse_id_tables(lua_dir)
    print(f'      태그={len(ids["tag"])}  세트={len(ids["setid"])}  룬={len(ids["runeid"])}')

    print('[2/6] runeset_info.lub 파싱...')
    set_info, grade_tbl, grade_tbl_fail = parse_runeset_info(lua_dir, ids)
    total_sets = sum(len(v) for v in set_info.values())
    print(f'      세트 합계={total_sets}  GradeTable 타입={len(grade_tbl)}')

    print('[3/6] runeset_reward.lub 파싱...')
    rewards = parse_rewards(lua_dir, ids)

    print('[4/6] runeSystem_table.lub 파싱...')
    item_list = parse_item_list(lua_dir)
    print(f'      아이템 리스트 항목={len(item_list)}')

    print('[5/6] rune_info.lub 파싱...')
    rune_info = parse_rune_info(lua_dir, ids)
    total_runes = sum(len(v) for v in rune_info.values())
    print(f'      룬 조각 합계={total_runes}')

    print('[6/6] item_db 에서 아이템 ID 맵 구성...')
    item_map = build_item_map(db_dir)
    print(f'      아이템 수={len(item_map)}')

    # 기존 Scripts 보존
    rune_db_path     = db_dir / 'rune_db.yml'
    runebook_db_path = db_dir / 'runebook_db.yml'
    runedecompo_path = db_dir / 'runedecomposition_db.yml'

    print('\n기존 rune_db.yml 에서 Scripts 추출...')
    existing_scripts = extract_scripts(rune_db_path)
    print(f'  Scripts 보존 세트 수: {len(existing_scripts)}')

    print('\n파일 생성 중:')
    write_rune_db(rune_db_path, ids, set_info, grade_tbl, grade_tbl_fail,
                   rewards, item_list, item_map, existing_scripts)
    write_runebook_db(runebook_db_path, ids, rune_info, item_list, item_map)
    write_runedecompo_db(runedecompo_path)

    print()
    print('완료!')
    if existing_scripts:
        print(f'  [OK] {len(existing_scripts)}개 세트의 Scripts 가 보존되었습니다.')
    new_sets = total_sets - len(existing_scripts)
    if new_sets > 0:
        print(f'  [주의] {new_sets}개 세트에 Scripts 가 없습니다. 필요하면 직접 추가하세요.')


if __name__ == '__main__':
    main()
