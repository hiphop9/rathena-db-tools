using System.Collections.Generic;

namespace ItemDbGenerator
{
    /// <summary>
    /// 화면 문구 한글 ↔ 영문.
    ///
    /// 키는 한글 원문이다. 코드에는 한글을 그대로 쓰고, 영문일 때만 바꿔 끼운다.
    /// 그래야 표에 없는 문구가 생겨도 한글로는 멀쩡히 나온다. 빠뜨려도 화면이
    /// 비지 않는다.
    ///
    /// 로그 문구는 아직 한글이다. 여기 있는 건 화면(GUI) 뿐이다.
    /// 로그까지 옮기려면 단계별 메시지 700줄을 손봐야 하는데, 그중에는
    /// "둔기" "양손도끼" 처럼 번역하면 안 되는 자료 문자열이 섞여 있다.
    /// </summary>
    public static class Lang
    {
        public static bool En;

        public static string T(string ko)
        {
            if (!En) return ko;
            string v;
            return Map.TryGetValue(ko, out v) ? v : ko;
        }

        private static readonly Dictionary<string, string> Map = new Dictionary<string, string>
        {
            // ── 창·구역 ──
            ["Item DB Generator  —  누락 아이템 일괄 추가"] = "Item DB Generator  —  bulk-add missing items",
            ["① rAthena 폴더"] = "① rAthena folder",
            ["② 클라이언트 자료"] = "② Client data",
            ["③ 생성 단계"] = "③ Stages",
            ["④ divine-pride 보조조회 (선택) — lua 로 종류를 못 가린 아이템만 조회합니다"]
                = "④ divine-pride lookup (optional) — only for items whose type the lua could not settle",
            ["진행 로그"] = "Log",

            // ── 입력 ──
            ["나머지 자료를 GRF / GPF 에서 자동으로 읽기"] = "Read the rest from GRF / GPF automatically",
            ["위에 있는 것부터 찾습니다. 없으면 다음 GRF 로 넘어갑니다."]
                = "Searched top to bottom. Falls through to the next GRF when not found.",
            ["파일 직접 선택"] = "Pick files myself",
            ["찾기..."] = "Browse...",
            ["추가..."] = "Add...",
            ["제거"] = "Remove",
            ["▲ 위로"] = "▲ Up",
            ["▼ 아래로"] = "▼ Down",
            ["사용"] = "Enable",
            ["받아온 정보는 divinepride_cache.txt 에 저장되어 다음 실행부터는 조회하지 않습니다."]
                = "Answers are cached in divinepride_cache.txt and not fetched again.",

            // ── 단계 ──
            ["0단계  기존 엔트리 교정 (이미 적용한 파일 복구)"]
                = "Stage 0  Repair existing entries (fix files already written)",
            ["1단계  의상 스톤 + 인챈트 카드"] = "Stage 1  Costume stones + enchant cards",
            ["1단계  스톤 상자 + 아이템그룹"] = "Stage 1  Stone boxes + item groups",
            ["1단계  IG_ 상수 (src/map, 재컴파일 필요)"] = "Stage 1  IG_ constants (src/map, needs rebuild)",
            ["1단계  의상 장비"] = "Stage 1  Costume equipment",
            ["1단계  의상 세트효과"] = "Stage 1  Costume combos",
            ["2단계  나머지 누락 아이템 전체"] = "Stage 2  All remaining missing items",
            ["2단계  세트효과 (item_combos.yml)"] = "Stage 2  Combos (item_combos.yml)",
            ["3단계  라피네 상자 (laphine_*.yml)"] = "Stage 3  Laphine boxes (laphine_*.yml)",
            ["4단계  한글화  아이템 이름"] = "Stage 4  Localize  item names",
            ["4단계  한글화  몹 이름"] = "Stage 4  Localize  mob names",
            ["4단계  한글화  스킬 이름"] = "Stage 4  Localize  skill names",
            ["5단계  모자효과 상수 (src/map, 재컴파일 필요)"]
                = "Stage 5  Hat effect constants (src/map, needs rebuild)",
            ["6단계  라피네 보상 (gnjoy 공식 확률표)"] = "Stage 6  Laphine rewards (official gnjoy table)",
            ["7단계  아이템 리폼/조율 (item_reform.yml)"] = "Stage 7  Item reform (item_reform.yml)",
            ["8단계  없는 스킬 보충 (순정 rAthena 용)"]
                = "Stage 8  Add missing skills (for stock rAthena)",
            ["9단계  말랑도 NPC — rAthena 원본"] = "Stage 9  Malangdo NPC — rAthena original",
            ["9단계  말랑도 NPC — Santa (한글본)"] = "Stage 9  Malangdo NPC — Santa (Korean fork)",
            ["10단계  랜덤옵션 그룹 (gnjoy 확률표)"] = "Stage 10  Random option groups (gnjoy table)",
            ["기존 Script 가 클라이언트와 다르면 교체"] = "Replace existing Script when it differs from the client",
            ["저장 전 .bak 백업"] = "Write a .bak before saving",

            // ── 버튼·상태 ──
            ["미리보기 (저장 안 함)"] = "Preview (writes nothing)",
            ["적용 — 누락 아이템을 item_db 에 추가"] = "Apply — add missing items to item_db",
            ["경로를 지정한 뒤 [미리보기] 로 먼저 확인하세요."]
                = "Set the paths, then check with [Preview] first.",
            ["rAthena 폴더를 선택하세요."] = "Choose the rAthena folder.",
            ["✓ db/re 확인"] = "✓ db/re found",

            // ── 알림 ──
            ["itemInfo 파일을 찾을 수 없습니다."] = "Cannot find the itemInfo file.",
            ["GRF / GPF 를 찾을 수 없습니다."] = "Cannot find the GRF / GPF.",
            ["item_db 파일들 끝에 누락 아이템을 추가합니다.\n기존 항목은 건드리지 않습니다.\n\n계속할까요?"]
                = "Missing items will be appended to the item_db files.\n"
                + "Existing entries are left alone.\n\nContinue?",
            ["itemInfo_true.lub  (클라이언트 System 폴더)"] = "itemInfo_true.lub  (client System folder)",
            ["클라이언트\\System\\itemInfo_true.lub"] = "client\\System\\itemInfo_true.lub",
            ["모든 파일"] = "All files",
            ["텍스트"] = "Text",
            ["경로 오류"] = "Path error",
            ["적용 확인"] = "Confirm",
            ["rAthena 최상위 폴더"] = "rAthena root folder",
            ["rAthena 폴더가 존재하지 않습니다."] = "That rAthena folder does not exist.",
            ["db/re/item_db_etc.yml 이 없습니다."] = "db/re/item_db_etc.yml is missing.",
            ["divine-pride.net API 키"] = "divine-pride.net API key",
            ["GRF / GPF  (여러 개 선택 가능)"] = "GRF / GPF  (multiple selection allowed)",
            ["미리보기 실행 중..."] = "Previewing...",
            ["적용 중..."] = "Applying...",
            ["실패. 로그를 확인하세요."] = "Failed. Check the log.",
            ["미리보기 완료. 문제 없으면 [적용]."] = "Preview done. Hit [Apply] if it looks right.",
            ["적용 완료."] = "Applied.",
            ["11단계  소모품 버프 상태이상 (src/map, 재컴파일 필요)"]
                = "Stage 11  Consumable buff statuses (src/map, needs rebuild)",
        };
    }
}
