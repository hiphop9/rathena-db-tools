# Laphine DB Generator (GRF)

클라이언트 루아(`lapineupgradebox.lub` / `lapineddukddakbox.lub`)를 GRF 또는 폴더에서
자동으로 찾아 rathena의 `laphine_upgrade.yml` / `laphine_synthesis.yml` 을 생성한다.
(`ItemEnchant_GRF.exe` 와 같은 방식)

## 사용법

1. **클라이언트 소스**: `📦 GRF` 로 GRF 파일을 고르거나, `📂 폴더` 로 추출된 폴더를 고른다.
   - GRF 를 고르면 내부 전체 경로를 이름으로 자동 탐색한다.
   - 폴더를 고르면 하위 폴더까지 재귀 탐색한다. `.lua` 로 풀어둔 파일도 인식한다.
2. **db 폴더**: rathena 의 `db` 폴더. `db/re/item_db*.yml` 로 아이템ID → AegisName 을 만들고,
   결과 yml 도 `db/re/` 에 저장한다.
3. `YML 파일 생성` 클릭.

## 필드 매핑

### laphine_upgrade.yml ← `tblLapineUpgradeBox.targets`

| lub | yml |
|---|---|
| `ItemID` | `Item` |
| `NeedRefineMin` | `MinimumRefine` (0 이면 생략) |
| `NeedRefineMax` | `MaximumRefine` (20 이면 생략) |
| `NeedOptionNumMin` | `RequiredRandomOptions` (0 이면 생략) |
| `NotSocketEnchantItem` | `CardsAllowed` (반전, false 일 때만 출력) |
| `TargetItems` | `TargetItems` |
| `NeedSource_String` | 항목 뒤 한글 주석 |

### laphine_synthesis.yml ← `tblLapineDdukddakBox.sources`

| lub | yml |
|---|---|
| `ItemID` | `Item` |
| `NeedCount` | `RequiredRequirementsCount` (1 이면 생략) |
| `NeedRefineMin` / `NeedRefineMax` | `MinimumRefine` / `MaximumRefine` |
| `SourceItems` | `Requirements` (Item / Amount) |

## 서버 전용 필드 처리

lub 에 없는 값은 **기존 yml 에서 아이템별로 읽어 그대로 재적용**한다.

- upgrade: `RandomOptionGroup`, `ResultRefine`, `ResultRefineMinimum`, `ResultRefineMaximum`
- synthesis: `RewardGroup`

`RewardGroup` 은 rathena 에서 **필수**인데 클라 lub 에는 존재하지 않는다.
기존 yml 에 값이 없는 신규 박스는 파일 끝에 `#` 주석 블록으로 출력되며
`RewardGroup: TODO_UNKNOWN_REWARD_GROUP` 이 붙는다.
`item_group_db` 에 그룹을 만든 뒤 값을 채우고 주석을 풀면 된다.

## item_db 에 없는 아이템 → 주석 처리

버리지 않고 `#` 를 **0열에** 붙여 남긴다. `#` 한 글자만 지우면 들여쓰기가 그대로 맞고,
item_db 에 아이템을 추가한 뒤 생성기를 다시 돌리면 자동으로 주석이 풀린다.

```yaml
      - Item: Ein_1H_Foxtail
#      - Item: Ein_AXE    # ID 520046 - item_db 미등록
```

박스 자체가 없거나 / 대상·재료가 전부 없거나 / `RewardGroup` 이 미정이면 **항목 전체**를 주석 처리한다.

```yaml
#  - Item: 26_5_BottomHat_UP    # ID 107026 - item_db 미등록 | 머메이드 로즈
#    MaximumRefine: 10
#    TargetItems:
#      - Item: 26_5_BottomHat1    # ID 420799 - item_db 미등록
```

## aegis_NNN 자리표시 이름

item_db 이름이 `aegis_480669` 처럼 자리표시면 lub 의 원래 이름을 주석으로 알려준다.
루아는 건드리지 않고 item_db 값을 그대로 쓴다.

```yaml
      - Item: aegis_480669    # lub: Manteau_Of_Excution
```

item_db 이름을 고치고 재생성하면 이 주석은 사라진다.

## 그 밖의 동작

- 클라 lub 에 없지만 기존 yml 에 있던 항목은 파일 끝에 **원문 그대로** 보존한다.
- 덮어쓰기 전 기존 파일을 `*.yml.bak` 으로 백업한다.
- 출력은 박스 아이템 ID 오름차순 → 실행할 때마다 결과가 동일(idempotent)하다.
- 재생성되는 항목 안에 손으로 적어둔 주석은 유지되지 않는다. (`.bak` 으로 확인할 것)
- 생성되는 yml 의 주석은 **우측 상단 `EN`/`한` 선택을 따라간다.** 영문 + 설명주석 해제 시
  출력이 순수 ASCII 가 된다. 파일은 항상 UTF-8(BOM 없음)로 저장한다.
- `lub 의 한글 아이템 설명을 주석으로 함께 넣기` 체크박스는 lub 의 `NeedSource_String`
  (예: `머메이드 로즈`) 을 항목 뒤에 붙일지 결정한다.

## 알려진 제약

- `data.grf` 처럼 GPakEx 로 암호화된 GRF 는 GRF.dll 이 activation code 를 요구해서 추출할 수 없다.
  암호화되지 않은 패치 GRF 를 고르거나 폴더로 추출해서 쓸 것.

## 빌드

```
dotnet build -c Release
```

`GRF.dll` / `Utilities.dll` / `ErrorManager.dll` / `Encryption.dll` (GRF Editor 라이브러리) 참조.
Costura.Fody 로 단일 exe (`LaphineDb_GRF.exe`) 로 묶인다.
