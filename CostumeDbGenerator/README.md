# Costume DB Generator

클라이언트 lua 에서 **의상 인챈트 스톤 / 인챈트 카드 / 스톤 상자** 를 뽑아
rAthena DB·src·NPC 에 반영하는 툴. (C# WinForms, .NET Framework 4.8)

기존 항목은 지우지 않는다. lua 에서 사라진 아이템도 DB 에 그대로 남는다.
있는 건 갱신, 없는 건 추가만 한다.

## 사용법

1. `CostumeDbGenerator.exe` 실행
2. **① rAthena 폴더** — 최상위 폴더 선택. `db/re`, `src/map`, `npc` 자동 인식 (✓ 표시 확인)
3. **② 클라이언트 lua**

   **itemInfo** — 항상 파일로 직접 고른다. GRF 가 아니라 클라이언트 `System` 폴더에 있다.
   (`System\itemInfo_true.lub`)

   **packageitem / equipProp** — 둘 중 하나로 고른다.

   - **GRF / GPF 에서 자동으로 읽기** (기본)
     GRF 하나만 고르면 안에서 찾아 임시폴더로 풀어 쓴다. 이름이 조금 달라도
     키워드로 한 번 더 찾는다. `.grf` `.gpf` `.thor` `.rgz` 와 풀어놓은 `data` 폴더를 지원한다.
   - **파일 직접 선택**

   | 항목 | 경로 예시 | 없으면 |
   |---|---|---|
   | packageitem | `data\luafiles514\lua files\probabilityinfo\packageitem.lub` | 아이템그룹 생성 건너뜀 |
   | equipProp | `data\luafiles514\lua files\equipmentproperties\equipmentproperties.lub` | 인챈트 Script·세트효과 건너뜀 |

4. **③ 생성 대상** 체크
5. **[미리보기]** 로 먼저 확인 → 문제 없으면 **[적용]**
6. `src/map` 이 바뀌었으면 **서버 재컴파일 필수**

`.lub`(컴파일된 lua)는 GRF.dll 로 자동 디컴파일하므로 그대로 넣으면 된다.
모든 파일은 CP949 로 읽고 쓴다.

## 건드리는 파일

| 파일 | 내용 |
|---|---|
| `db/re/item_db_etc.yml` | 스톤(`Type: Etc`) + 인챈트 카드(`Type: Card` / `SubType: Enchant`) |
| `db/re/item_db_usable.yml` | 스톤 상자(`Type: Usable`, `getgroupitem`) |
| `db/re/item_group_db.yml` | 상자 구성품 (packageitem 의 `id`/`prob`/`group` 그대로) |
| `db/re/item_db_equip.yml` | 의상 장비 (기본 꺼짐) |
| `db/re/item_combos.yml` | 인챈트 세트 효과 (기본 꺼짐) |
| `src/map/itemdb.hpp` | `enum e_item_group` 에 `IG_*` 추가 |
| `src/map/script_constants.hpp` | `export_constant(IG_*)` 추가 |
| `npc/re/merchants/malangdo_costume.txt` | 스톤→인챈트 매핑 배열 |

`itemdb.cpp` 가 `"IG_" + 그룹명` 을 `script_get_constant` 로 찾기 때문에
**src 상수를 추가하지 않으면 새 그룹은 로딩 단계에서 무시된다.** 그래서 src 수정이 필수다.

## Script 자동생성

`equipmentproperties.lub` 의 클라이언트 효과 정의를 rAthena `bonus` 로 옮긴다.
매핑은 추측이 아니라 **이미 구현되어 있는 카드들과 대조해서 확정**했다.

| lua | rAthena | 검증 |
|---|---|---|
| `AddDamage_SKID(1, 스킬ID, %)` | `bonus2 bSkillAtk,"<스킬명>",%` | 314건 전수 일치 |
| `AddExtParam(0, P, v)` | 파라미터 35종 표 | 표본 대조 |
| `AddMeleeAttackDamage(1, v)` | `bonus bShortAtkRate,v` | 표본 34 |
| `AddRangeAttackDamage(1, v)` | `bonus bLongAtkRate,v` | 표본 50 |
| `SubSpellCastTime(v)` | `bonus bVariableCastrate,-v` | 표본 32 |
| `SubSpellDelay(v)` | `bonus bDelayrate,-v` | 표본 19 |
| `AddSkillMDamage(속성, v)` | `bonus2 bMagicAtkEle,Ele_X,v` | 표본 33 |
| `AddDamage_Property` / `_Size` | `bonus2 bAddEle` / `bAddSize` | 표본 대조 |
| `GetSkillLevel(N)` | `getskilllv("<스킬명>")` | skill_db.yml |

발자국류는 수치가 아니라 이펙트라 `hateffect(FOOTPRINT_EF_*, true/false)` 로 만든다.
(rAthena `src/map/script.hpp` 의 314종이 클라이언트 ID 와 전부 일치함을 확인함)

변환 못한 구문은 `// TODO` 주석으로 남는다.

서버에 아직 없는 스킬(예: 드루이드 미적용 빌드) 때문에 실패한 경우는
로그에 스킬 ID 를 찍어준다. 나중에 그 직업을 넣고 툴을 다시 돌리면 채워진다.

## 세트 효과 (item_combos.yml)

`"~와 함께 장착 시"` 로 설명되는 효과다. 아이템 스크립트가 아니라 세트 효과라
`item_combos.yml` 로 나간다. 근거는 `equipmentproperties.lub` 의 `Combiitem` 테이블:

```lua
[2000003735] = { Item = { 314848, 314852 },
                 OnStartEquip = function() AddDamage_SKID(1, 6562, 10) end }
```

→

```yaml
  - Combos:
      - Combo:
          - Karnos_Robe    # 314848
          - Druid_Bottom    # 314852
    Script: |
      bonus2 bSkillAtk,"KR_ICE_SPLASH",10;
```

범위는 이 툴이 만든 인챈트 카드끼리의 조합으로 한정한다 (전체 4천여 건을 건드리지 않는다).
이미 있는 조합은 AegisName 집합으로 비교해서 건너뛴다. 파일 끝에 덧붙이기만 한다.

추가 변환: `SubSkillDelay(스킬ID, ms)` → `bonus2 bSkillCooldown,"<스킬>",-ms`

## AegisName

kRO 공식 AegisName 은 클라이언트에 없다. 그래서
1. 한글→영문 사전으로 기존 rAthena 작명 규칙을 최대한 따라가고
   (`MechanicStone_Top2`, `CherryBlossom_Foot_Robe` …)
2. 이름이 겹치면 `_2` 를 붙이고
3. 그래도 못 만들면 **`aegis_<ID>`** 로 두고 로그에 남긴다.
   이 서버 DB 가 이미 쓰고 있는 관례라 (`aegis_313065`, `aegis_1002623` …) 그대로 맞췄다.

exe 옆에 `aegisname_override.txt` 를 두면 직접 지정할 수 있다:

```
1002855 = CherryBlossom_Foot_Robe
313953  = CherryBlossom_Foot
```

## CLI

```
CostumeDbGenerator.exe --cli --root=C:\rathena --lua=...\itemInfo_true.lua
                       [--pkg=...\packageitem.lub] [--prop=...\equipmentproperties.lub]
                       [--grf=...\data.grf]
                       [--log=out.txt] [--apply] [--npc] [--equip] [--combos]
                       [--no-src] [--no-stones] [--no-boxes] [--no-backup]
```

`--grf` 를 주면 `--pkg` / `--prop` 대신 GRF 에서 찾는다. `--lua` 는 항상 따로 줘야 한다.

`--apply` 없으면 미리보기(파일 저장 없음). 로그는 `--log` 파일에 UTF-8 로 저장.

**`--npc`, `--equip`, `--combos` 는 켜야 동작한다** (GUI 도 기본 꺼짐).
NPC 는 스크립트 본문을, 의상 장비는 `item_db_equip.yml` 을 직접 건드리기 때문에
필요할 때만 선택해서 쓰도록 했다.

## 주의

- 적용 전 `git status` 로 작업 트리를 깨끗이 해두면 `git checkout --` 로 언제든 되돌릴 수 있다.
- `.bak` 백업이 기본으로 켜져 있다.
- 기존 항목의 `Script` 블록은 기본적으로 보존한다 (체크박스로 끌 수 있음).
