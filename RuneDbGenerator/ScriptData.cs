using System.Collections.Generic;

namespace RuneDbGenerator
{
    /// <summary>
    /// Hardcoded rune set script bonuses (setId → YAML block string).
    /// Format matches the Scripts section in rune_db.yml (8-space base indent).
    /// Used as built-in fallback when generating rune_db.yml from scratch.
    /// </summary>
    public static class ScriptData
    {
        public static readonly Dictionary<int, string> BuiltinScripts = new()
        {
            // ── EP17 ────────────────────────────────────────────────────────
            [1260000] = @"        Scripts:
          - Amount: 2
            Script: |
              .@val = (getupgrade_rune() / 3) * 2;
              if(.@val > 0){
                bonus bBaseAtk,.@val;
                bonus bMatk,.@val;
              }
          - Amount: 4
            Script: |
              bonus2 bAddSize,Size_Large,1;
              bonus2 bMagicAddSize,Size_Large,1;
              bonus bBaseAtk,10;
              bonus bMatk,10;
",
            [1260001] = @"        Scripts:
          - Amount: 2
            Script: |
              bonus bDef,100;
              bonus bMdef,25;
              .@val = getupgrade_rune() / 3;
              if(.@val > 0){
                bonus bMaxHPrate,.@val;
              }
",
            [1260002] = @"        Scripts:
          - Amount: 2
            Script: |
              bonus bMatkRate,2;
              bonus bAtkRate,2;
          - Amount: 3
            Script: |
              bonus bDelayrate,-4;
",
            [1260003] = @"        Scripts:
          - Amount: 2
            Script: |
              .@val = getupgrade_rune() / 5;
              if(.@val > 0){
                bonus bVariableCastrate,.@val*-1;
              }
          - Amount: 3
            Script: |
              bonus2 bAddEle,Ele_Neutral,3;
              bonus2 bMagicAddEle,Ele_Neutral,3;
",
            [1260004] = @"        Scripts:
          - Amount: 2
            Script: |
              bonus bCritAtkRate,30;
              .@val = (getupgrade_rune() / 5) * 2;
              if(.@val > 0){
                bonus bCritAtkRate,.@val * 10;
              }
          - Amount: 3
            Script: |
              bonus bCritAtkRate,50;
",
            [1260005] = @"        Scripts:
          - Amount: 2
            Script: |
              bonus bMatk,15;
              .@val = getupgrade_rune() / 3;
              if(.@val > 0){
                bonus bMatk,.@val * 3;
              }
          - Amount: 3
            Script: |
              bonus bMatkRate,1;
          - Amount: 4
            Script: |
              bonus bMatkRate,4;
",
            [1260006] = @"        Scripts:
          - Amount: 2
            Script: |
              .@val = getupgrade_rune() / 5;
              if(.@val > 0){
                bonus2 bAddEle,Ele_Water,.@val;
                bonus2 bMagicAddEle,Ele_Water,.@val;
                bonus2 bAddEle,Ele_Fire,.@val;
                bonus2 bMagicAddEle,Ele_Fire,.@val;
              }
          - Amount: 3
            Script: |
              bonus2 bAddEle,Ele_Water,2;
              bonus2 bMagicAddEle,Ele_Water,2;
              bonus2 bAddEle,Ele_Fire,2;
              bonus2 bMagicAddEle,Ele_Fire,2;
",
            [1260007] = @"        Scripts:
          - Amount: 2
            Script: |
              .@val = getupgrade_rune() / 5;
              if(.@val > 0){
                bonus2 bAddRace,RC_Plant,.@val;
                bonus2 bMagicAddRace,RC_Plant,.@val;
                bonus2 bAddRace,RC_Fish,.@val;
                bonus2 bMagicAddRace,RC_Fish,.@val;
              }
          - Amount: 4
            Script: |
              bonus2 bAddRace,RC_Plant,2;
              bonus2 bMagicAddRace,RC_Plant,2;
              bonus2 bAddRace,RC_Fish,3;
              bonus2 bMagicAddRace,RC_Fish,3;
          - Amount: 6
            Script: |
              bonus2 bAddSize,Size_Small,3;
              bonus2 bAddSize,Size_Medium,3;
              bonus2 bAddSize,Size_Large,3;
              bonus2 bMagicAddSize,Size_Small,3;
              bonus2 bMagicAddSize,Size_Medium,3;
              bonus2 bMagicAddSize,Size_Large,3;
",
            [1260008] = @"        Scripts:
          - Amount: 2
            Script: |
              .@val = getupgrade_rune() / 5;
              if(.@val > 0){
                bonus2 bAddEle,Ele_Dark,.@val;
                bonus2 bMagicAddEle,Ele_Dark,.@val;
                bonus2 bAddEle,Ele_Ghost,.@val;
                bonus2 bMagicAddEle,Ele_Ghost,.@val;
              }
          - Amount: 3
            Script: |
              bonus2 bAddEle,Ele_Dark,2;
              bonus2 bMagicAddEle,Ele_Dark,2;
              bonus2 bAddEle,Ele_Ghost,3;
              bonus2 bMagicAddEle,Ele_Ghost,3;
          - Amount: 5
            Script: |
              bonus bAtkRate,7;
              bonus bMatkRate,7;
",
            [1260009] = @"        Scripts:
          - Amount: 2
            Script: |
              .@val = getupgrade_rune() / 3;
              if(.@val > 0){
                bonus2 bAddRace,RC_Angel,.@val;
                bonus2 bMagicAddRace,RC_Angel,.@val;
              }
          - Amount: 3
            Script: |
              bonus bLongAtkRate,2;
          - Amount: 4
            Script: |
              bonus bLongAtkRate,5;
",
            [1260010] = @"        Scripts:
          - Amount: 2
            Script: |
              .@val = getupgrade_rune() / 3;
              if(.@val > 0){
                bonus bBaseAtk,.@val * 3;
                bonus bMatk,.@val * 3;
              }
              .@val2 = getupgrade_rune() / 5;
              if(.@val2 > 0){
                bonus bMaxHPrate,.@val2;
                bonus bMaxSPrate,.@val2;
              }
          - Amount: 4
            Script: |
              bonus bMaxHPrate,1;
              bonus bMaxSPrate,1;
              bonus bBaseAtk,15;
              bonus bMatk,15;
          - Amount: 5
            Script: |
              bonus bMaxHPrate,3;
              bonus bMaxSPrate,3;
              bonus bBaseAtk,45;
              bonus bMatk,45;
",
            [1260011] = @"        Scripts:
          - Amount: 2
            Script: |
              .@val = getupgrade_rune() / 5;
              if(.@val > 0){
                bonus2 bAddEle,Ele_Dark,.@val;
                bonus2 bMagicAddEle,Ele_Dark,.@val;
              }
          - Amount: 4
            Script: |
              bonus2 bAddEle,Ele_Dark,3;
              bonus2 bMagicAddEle,Ele_Dark,3;
          - Amount: 5
            Script: |
              .@val = getupgrade_rune() / 15;
              if(.@val > 0){
                bonus2 bHPDrainRate,200,2;
              }
",
            [1260012] = @"        Scripts:
          - Amount: 2
            Script: |
              .@val = getupgrade_rune() / 3;
              if(.@val > 0){
                bonus2 bAddEle,Ele_Ghost,.@val;
                bonus2 bMagicAddEle,Ele_Ghost,.@val;
              }
          - Amount: 4
            Script: |
              bonus2 bAddEle,Ele_Ghost,2;
              bonus2 bMagicAddEle,Ele_Ghost,2;
          - Amount: 6
            Script: |
              .@val = getupgrade_rune() / 15;
              if(.@val > 0){
                bonus2 bSPDrainRate,100,1;
              }
",
            // ── EP18 ────────────────────────────────────────────────────────
            [1260014] = @"        Scripts:
          - Amount: 2
            Script: |
              bonus2 bAddRace,RC_DemiHuman,10;
              bonus2 bMagicAddRace,RC_DemiHuman,10;
              .@val = getupgrade_rune() / 3;
              if(.@val > 0){
                bonus2 bAddRace,RC_DemiHuman,.@val;
                bonus2 bMagicAddRace,RC_DemiHuman,.@val;
              }
",
            [1260015] = @"        Scripts:
          - Amount: 2
            Script: |
              .@val = getupgrade_rune() / 5;
              if(.@val > 0){
                bonus bAtkRate,.@val;
              }
          - Amount: 3
            Script: |
              bonus bAtkRate,3;
",
            [1260016] = @"        Scripts:
          - Amount: 2
            Script: |
              .@val = getupgrade_rune() / 5;
              if(.@val > 0){
                bonus bMatkRate,.@val;
              }
          - Amount: 3
            Script: |
              bonus bMatkRate,2;
",
            [1260017] = @"        Scripts:
          - Amount: 2
            Script: |
              .@val = getupgrade_rune() / 5;
              if(.@val > 0){
                bonus bLongAtkRate,.@val;
              }
          - Amount: 3
            Script: |
              bonus bLongAtkRate,3;
",
            [1260018] = @"        Scripts:
          - Amount: 2
            Script: |
              bonus bCritAtkRate,20;
          - Amount: 3
            Script: |
              bonus bCritical,3;
              .@val = getupgrade_rune() / 3;
              if(.@val > 0){
                bonus bCritical,.@val;
              }
          - Amount: 4
            Script: |
              bonus bCritAtkRate,30;
",
            [1260019] = @"        Scripts:
          - Amount: 2
            Script: |
              bonus2 bAddEle,Ele_Dark,3;
              bonus2 bMagicAddEle,Ele_Dark,3;
          - Amount: 3
            Script: |
              bonus2 bAddRace,RC_Undead,3;
              bonus2 bMagicAddRace,RC_Undead,3;
              .@val = getupgrade_rune() / 3;
              if(.@val > 0){
                bonus2 bAddEle,Ele_Fire,.@val * 2;
                bonus2 bMagicAddEle,Ele_Fire,.@val * 2;
              }
",
            [1260020] = @"        Scripts:
          - Amount: 2
            Script: |
              bonus bBaseAtk,10;
              bonus bMatk,10;
              .@val = getupgrade_rune() / 3;
              if(.@val > 0){
                bonus bBaseAtk,.@val * 3;
                bonus bMatk,.@val * 3;
              }
          - Amount: 4
            Script: |
              .@val = getupgrade_rune() / 3;
              if(.@val > 0){
                bonus bCritical,.@val;
                bonus bAspdRate,.@val;
              }
          - Amount: 6
            Script: |
              bonus bMaxHPrate,2;
              bonus bMaxSPrate,2;
              .@val = getupgrade_rune() / 3;
              if(.@val > 0){
                bonus bMaxHPrate,.@val;
                bonus bMaxSPrate,.@val;
              }
",
            [1260021] = @"        Scripts:
          - Amount: 2
            Script: |
              autobonus ""{ bonus2 bHPDrainRate,50,5; }"",20,10000,BF_WEAPON;
          - Amount: 3
            Script: |
              bonus bSkillUseSPrate,-5;
              .@val = getupgrade_rune() / 3;
              if(.@val > 0){
                bonus bSkillUseSPrate,.@val * -2;
              }
",
            [1260022] = @"        Scripts:
          - Amount: 2
            Script: |
              bonus2 bAddRace,RC_DemiHuman,10;
              bonus2 bMagicAddRace,RC_DemiHuman,10;
          - Amount: 3
            Script: |
              bonus2 bAddRace,RC_DemiHuman,15;
              bonus2 bMagicAddRace,RC_DemiHuman,15;
              .@val = getupgrade_rune() / 3;
              if(.@val > 0){
                bonus2 bAddRace,RC_DemiHuman,.@val * 3;
                bonus2 bMagicAddRace,RC_DemiHuman,.@val * 3;
              }
",
            // ── EP19 ────────────────────────────────────────────────────────
            [1260023] = @"        Scripts:
          - Amount: 2
            Script: |
              bonus2 bAddRace,RC_Formless,10;
              bonus2 bMagicAddRace,RC_Formless,10;
              .@val = getupgrade_rune() / 3;
              if(.@val > 0){
                bonus2 bAddRace,RC_Formless,.@val;
                bonus2 bMagicAddRace,RC_Formless,.@val;
              }
",
            [1260024] = @"        Scripts:
          - Amount: 2
            Script: |
              bonus bBaseAtk,35;
              bonus bMatk,35;
          - Amount: 4
            Script: |
              bonus bPAtk,2;
              bonus bSMatk,2;
              .@val = getupgrade_rune() / 5;
              if(.@val > 0){
                bonus bPAtk,.@val;
                bonus bSMatk,.@val;
              }
          - Amount: 6
            Script: |
              bonus bAtkRate,4;
              bonus bLongAtkRate,4;
              bonus bMatkRate,3;
",
            [1260025] = @"        Scripts:
          - Amount: 2
            Script: |
              bonus bRes,55;
              bonus bMres,55;
              .@val = getupgrade_rune() / 3;
              if(.@val > 0){
                bonus bWis,.@val * 2;
                bonus bSta,.@val * 2;
                bonus bRes,.@val * 5;
                bonus bMres,.@val * 5;
              }
",
            [1260026] = @"        Scripts:
          - Amount: 2
            Script: |
              bonus bSMatk,15;
              bonus bMatkRate,15;
              .@val = getupgrade_rune() / 3;
              if(.@val > 0){
                bonus bMatkRate,.@val * 3;
                bonus2 bMagicAddRace,RC_Undead,.@val * 4;
              }
",
            [1260027] = @"        Scripts:
          - Amount: 2
            Script: |
              bonus bPAtk,2;
              bonus bSkillUseSPrate,-5;
              .@val = getupgrade_rune() / 3;
              if(.@val > 0){
                bonus bLongAtkRate,.@val;
              }
          - Amount: 3
            Script: |
              bonus bLongAtkRate,4;
              bonus bSkillUseSPrate,-5;
",
            [1260028] = @"        Scripts:
          - Amount: 2
            Script: |
              .@val = getupgrade_rune() / 5;
              if(.@val > 0){
                bonus bMaxHPrate,.@val;
                bonus bMaxSPrate,.@val;
              }
          - Amount: 3
            Script: |
              bonus bMaxHPrate,4;
              bonus bMaxSPrate,4;
",
            [1260029] = @"        Scripts:
          - Amount: 2
            Script: |
              bonus bCritical,-3;
              bonus bCritAtkRate,40;
          - Amount: 3
            Script: |
              bonus bCrt,1;
              .@val = getupgrade_rune() / 3;
              if(.@val > 0){
                bonus bCritical,.@val * 2;
                bonus bCritAtkRate,.@val * 20;
              }
",
            [1260030] = @"        Scripts:
          - Amount: 2
            Script: |
              bonus bSMatk,3;
              bonus bSkillUseSPrate,-5;
              .@val = getupgrade_rune() / 5;
              if(.@val > 0){
                bonus2 bMagicAddRace,RC_Brute,.@val;
                bonus2 bMagicAddRace,RC_Fish,.@val;
                bonus2 bMagicAddRace,RC_Insect,.@val;
                bonus2 bMagicAddRace,RC_DemiHuman,.@val;
              }
          - Amount: 3
            Script: |
              bonus2 bMagicAddRace,RC_Brute,5;
              bonus2 bMagicAddRace,RC_Fish,5;
              bonus2 bMagicAddRace,RC_Insect,5;
              bonus2 bMagicAddRace,RC_DemiHuman,5;
              bonus bSkillUseSPrate,-5;
",
            [1260031] = @"        Scripts:
          - Amount: 2
            Script: |
              bonus bPAtk,2;
              bonus bSkillUseSPrate,-5;
              .@val = getupgrade_rune() / 3;
              if(.@val > 0){
                bonus bAtkRate,.@val;
              }
          - Amount: 3
            Script: |
              bonus bAtkRate,4;
              bonus bSkillUseSPrate,-5;
",
            [1260032] = @"        Scripts:
          - Amount: 2
            Script: |
              bonus2 bAddRace,RC_Plant,6;
              bonus2 bMagicAddRace,RC_Plant,6;
              .@val = getupgrade_rune() / 5;
              if(.@val > 0){
                bonus2 bAddRace,RC_Plant,.@val * 3;
                bonus2 bMagicAddRace,RC_Plant,.@val * 3;
              }
          - Amount: 3
            Script: |
              bonus2 bAddRace,RC_Fish,6;
              bonus2 bMagicAddRace,RC_Fish,6;
              .@val = getupgrade_rune() / 5;
              if(.@val > 0){
                bonus2 bAddRace,RC_Fish,.@val * 3;
                bonus2 bMagicAddRace,RC_Fish,.@val * 3;
              }
          - Amount: 4
            Script: |
              bonus2 bAddRace,RC_DemiHuman,6;
              bonus2 bMagicAddRace,RC_DemiHuman,6;
              .@val = getupgrade_rune() / 5;
              if(.@val > 0){
                bonus2 bAddRace,RC_DemiHuman,.@val * 3;
                bonus2 bMagicAddRace,RC_DemiHuman,.@val * 3;
              }
",
            // ── EP20 ────────────────────────────────────────────────────────
            [1260037] = @"        Scripts:
          - Amount: 2
            Script: |
              .@val = getupgrade_rune() / 3;
              if(.@val > 0){
                bonus2 bAddRace,RC_DemiHuman,.@val;
                bonus2 bMagicAddRace,RC_DemiHuman,.@val;
              }
          - Amount: 3
            Script: |
              bonus2 bAddRace,RC_DemiHuman,7;
              bonus2 bMagicAddRace,RC_DemiHuman,7;
",
            [1260038] = @"        Scripts:
          - Amount: 2
            Script: |
              bonus bMaxHPrate,2;
              bonus bPow,3;
              bonus bCon,3;
              .@val = getupgrade_rune() / 5;
              if(.@val > 0){
                bonus bMaxHPrate,.@val;
                bonus bMaxSPrate,.@val;
              }
          - Amount: 3
            Script: |
              bonus bMaxHPrate,5;
              bonus bPow,5;
              bonus bCon,5;
              .@val = getupgrade_rune() / 3;
              if(.@val > 0){
                bonus bMaxHPrate,.@val;
                bonus bPow,.@val;
                bonus bCon,.@val;
              }
",
            [1260039] = @"        Scripts:
          - Amount: 2
            Script: |
              bonus bPAtk,20;
              bonus bMatkRate,15;
              .@val = getupgrade_rune() / 3;
              if(.@val > 0){
                bonus bMatkRate,.@val * 2;
                bonus bAtkRate,.@val * 4;
                bonus bLongAtkRate,.@val * 4;
              }
",
            [1260040] = @"        Scripts:
          - Amount: 2
            Script: |
              bonus bCritical,7;
              bonus bPAtk,2;
              .@val = getupgrade_rune() / 5;
              if(.@val > 0){
                bonus bCritical,.@val;
              }
          - Amount: 3
            Script: |
              bonus bAtkRate,4;
              bonus bLongAtkRate,4;
              bonus bSkillUseSPrate,-4;
",
            [1260041] = @"        Scripts:
          - Amount: 2
            Script: |
              bonus bMaxHPrate,2;
              bonus bSpl,3;
              bonus bCon,3;
              .@val = getupgrade_rune() / 5;
              if(.@val > 0){
                bonus bMaxHPrate,.@val;
                bonus bMaxSPrate,.@val;
              }
          - Amount: 3
            Script: |
              bonus bMaxHPrate,5;
              bonus bSpl,5;
              bonus bCon,5;
              .@val = getupgrade_rune() / 3;
              if(.@val > 0){
                bonus bMaxHPrate,.@val;
                bonus bSpl,.@val;
                bonus bCon,.@val;
              }
",
            [1260042] = @"        Scripts:
          - Amount: 2
            Script: |
              bonus bCritical,7;
              bonus bSMatk,2;
              .@val = getupgrade_rune() / 5;
              if(.@val > 0){
                bonus bCritical,.@val;
              }
          - Amount: 3
            Script: |
              bonus2 bMagicAddEle,Ele_Fire,5;
              bonus2 bMagicAddEle,Ele_Wind,5;
              bonus2 bMagicAddEle,Ele_Water,5;
              bonus2 bMagicAddEle,Ele_Earth,5;
              bonus bSkillUseSPrate,-4;
",
            [1260043] = @"        Scripts:
          - Amount: 2
            Script: |
              bonus bCritical,3;
              bonus bCritAtkRate,30;
          - Amount: 4
            Script: |
              bonus bCritical,5;
              bonus bCritAtkRate,100;
              bonus bCrt,3;
",
            [1260044] = @"        Scripts:
          - Amount: 2
            Script: |
              bonus bAtkRate,4;
              bonus bLongAtkRate,4;
              bonus bMatkRate,3;
          - Amount: 4
            Script: |
              bonus bRes,15;
              bonus bMres,15;
              .@val = getupgrade_rune() / 3;
              if(.@val > 0){
                bonus bRes,.@val * 3;
                bonus bMres,.@val * 3;
              }
          - Amount: 5
            Script: |
              bonus bVariableCastrate,-5;
              .@val = getupgrade_rune() / 3;
              if(.@val > 0){
                bonus bVariableCastrate,.@val * -1;
              }
",
            // ── EP21 ────────────────────────────────────────────────────────
            [1260048] = @"        Scripts:
          - Amount: 2
            Script: |
              bonus2 bAddRace,RC_DemiHuman,7;
              bonus2 bMagicAddRace,RC_DemiHuman,7;
              .@val = getupgrade_rune() / 3;
              if(.@val > 0){
                bonus2 bAddRace,RC_DemiHuman,.@val;
                bonus2 bMagicAddRace,RC_DemiHuman,.@val;
              }
",
            [1260049] = @"        Scripts:
          - Amount: 2
            Script: |
              bonus2 bAddRace,RC_Brute,10;
              bonus2 bMagicAddRace,RC_Brute,10;
              bonus2 bAddRace,RC_Formless,10;
              bonus2 bMagicAddRace,RC_Formless,10;
          - Amount: 3
            Script: |
              bonus2 bAddRace,RC_Undead,3;
              bonus2 bMagicAddRace,RC_Undead,3;
              .@val = getupgrade_rune() / 3;
              if(.@val > 0){
                bonus2 bAddRace,RC_Undead,.@val;
                bonus2 bMagicAddRace,RC_Undead,.@val;
              }
",
            [1260050] = @"        Scripts:
          - Amount: 2
            Script: |
              bonus bAtkRate,4;
              .@val = getupgrade_rune() / 3;
              if(.@val > 0){
                bonus bAtkRate,.@val;
              }
",
            [1260051] = @"        Scripts:
          - Amount: 2
            Script: |
              bonus bMaxHPrate,3;
              .@val = getupgrade_rune() / 5;
              if(.@val > 0){
                bonus bMaxHPrate,.@val * 3;
              }
",
            [1260052] = @"        Scripts:
          - Amount: 2
            Script: |
              bonus2 bAddRace,RC_DemiHuman,2;
              bonus2 bMagicAddRace,RC_DemiHuman,2;
              .@val = getupgrade_rune() / 3;
              if(.@val > 0){
                bonus2 bAddRace,RC_DemiHuman,.@val;
                bonus2 bMagicAddRace,RC_DemiHuman,.@val;
              }
          - Amount: 3
            Script: |
              bonus2 bAddRace,RC_DemiHuman,3;
              bonus2 bMagicAddRace,RC_DemiHuman,3;
",
            [1260053] = @"        Scripts:
          - Amount: 2
            Script: |
              bonus bLongAtkRate,4;
              .@val = getupgrade_rune() / 3;
              if(.@val > 0){
                bonus bLongAtkRate,.@val;
              }
          - Amount: 3
            Script: |
              bonus bCrt,3;
              bonus bCritAtkRate,120;
          - Amount: 5
            Script: |
              bonus bCritical,6;
              .@val = getupgrade_rune() / 3;
              if(.@val > 0){
                bonus bCritical,.@val;
              }
",
            [1260054] = @"        Scripts:
          - Amount: 2
            Script: |
              bonus bMaxSPrate,5;
              .@val = getupgrade_rune() / 3;
              if(.@val > 0){
                bonus bMaxSPrate,.@val * 2;
              }
          - Amount: 4
            Script: |
              bonus bVariableCastrate,-5;
              .@val = getupgrade_rune() / 5;
              if(.@val > 0){
                bonus bVariableCastrate,.@val * -1;
              }
",
            [1260055] = @"        Scripts:
          - Amount: 2
            Script: |
              bonus bAtkRate,6;
              bonus bLongAtkRate,6;
              .@val = getupgrade_rune() / 3;
              if(.@val > 0){
                bonus bAtkRate,.@val;
                bonus bLongAtkRate,.@val;
              }
          - Amount: 4
            Script: |
              bonus bPAtk,20;
              bonus bAtkRate,4;
              bonus bLongAtkRate,4;
          - Amount: 6
            Script: |
              bonus bCritical,15;
              bonus bCritAtkRate,350;
              .@val = getupgrade_rune() / 3;
              if(.@val > 0){
                bonus bCritAtkRate,.@val * 50;
              }
",
            [1260056] = @"        Scripts:
          - Amount: 2
            Script: |
              bonus bSMatk,20;
              .@val = getupgrade_rune() / 3;
              if(.@val > 0){
                bonus bSMatk,.@val * 4;
              }
          - Amount: 5
            Script: |
              bonus2 bMagicAddEle,Ele_Fire,25;
              bonus2 bMagicAddEle,Ele_Water,25;
              bonus2 bMagicAddEle,Ele_Wind,25;
              bonus2 bMagicAddEle,Ele_Earth,25;
              .@val = getupgrade_rune() / 3;
              if(.@val > 0){
                bonus2 bMagicAddEle,Ele_Fire,.@val * 3;
                bonus2 bMagicAddEle,Ele_Water,.@val * 3;
                bonus2 bMagicAddEle,Ele_Wind,.@val * 3;
                bonus2 bMagicAddEle,Ele_Earth,.@val * 3;
              }
",
            [1260057] = @"        Scripts:
          - Amount: 2
            Script: |
              bonus2 bAddRace,RC_Boss,20;
              bonus2 bAddRace,RC_NonBoss,5;
              .@val = getupgrade_rune();
              if(.@val > 0){
                bonus2 bAddRace,RC_NonBoss,.@val;
              }
",
            // ── Ch01 ────────────────────────────────────────────────────────
            [1260045] = @"        Scripts:
          - Amount: 2
            Script: |
              bonus2 bAddRace,RC_DemiHuman,2;
              bonus2 bMagicAddRace,RC_DemiHuman,2;
              .@val = getupgrade_rune() / 3;
              if(.@val > 0){
                bonus2 bAddRace,RC_DemiHuman,.@val * 3;
                bonus2 bMagicAddRace,RC_DemiHuman,.@val * 3;
              }
",
            [1260046] = @"        Scripts:
          - Amount: 2
            Script: |
              bonus2 bAddRace,RC_DemiHuman,10;
              bonus2 bMagicAddRace,RC_DemiHuman,10;
              .@val = getupgrade_rune() / 3;
              if(.@val > 0){
                bonus2 bAddRace,RC_DemiHuman,.@val * 3;
                bonus2 bMagicAddRace,RC_DemiHuman,.@val * 3;
              }
          - Amount: 3
            Script: |
              bonus bPow,10;
              bonus bSpl,10;
              bonus bCon,10;
              bonus bCrt,10;
              bonus bPAtk,15;
              bonus bSMatk,15;
          - Amount: 5
            Script: |
              bonus bMaxHPrate,5;
              .@val = getupgrade_rune() / 3;
              if(.@val > 0){
                bonus bMaxHPrate,.@val * 3;
              }
",
            // 1260047 Rt_Ch01_Extra — no scripts (non-upgradeable set)
            [1260059] = @"        Scripts:
          - Amount: 2
            Script: |
              bonus2 bAddRace,RC_NonBoss,5;
              .@val = getupgrade_rune() / 3;
              if(.@val > 0){
                bonus2 bAddRace,RC_NonBoss,.@val;
              }
          - Amount: 3
            Script: |
              bonus2 bAddRace,RC_Boss,15;
",
            [1260060] = @"        Scripts:
          - Amount: 2
            Script: |
              bonus2 bAddEle,Ele_Fire,5;
              bonus2 bMagicAddEle,Ele_Fire,5;
              bonus2 bAddEle,Ele_Water,5;
              bonus2 bMagicAddEle,Ele_Water,5;
              bonus2 bAddEle,Ele_Wind,5;
              bonus2 bMagicAddEle,Ele_Wind,5;
              bonus2 bAddEle,Ele_Earth,5;
              bonus2 bMagicAddEle,Ele_Earth,5;
              .@val = getupgrade_rune();
              if(.@val > 0){
                bonus2 bHPDrainRate,35,35;
              }
",
            [1260061] = @"        Scripts:
          - Amount: 2
            Script: |
              bonus bDef,150;
              bonus bMdef,15;
              .@val = getupgrade_rune() / 3;
              if(.@val > 0){
                bonus bDef,.@val * 15;
                bonus bMdef,.@val * 2;
              }
          - Amount: 3
            Script: |
              bonus bMaxHPrate,3;
",
            [1260062] = @"        Scripts:
          - Amount: 2
            Script: |
              .@val = getupgrade_rune() / 3;
              if(.@val > 0){
                bonus bPow,.@val;
                bonus bCon,.@val;
                bonus bSpl,.@val;
                bonus bCrt,.@val;
                bonus bPAtk,.@val * 3;
                bonus bSMatk,.@val * 3;
              }
          - Amount: 3
            Script: |
              bonus bVariableCastrate,-3;
              .@val = getupgrade_rune() / 3;
              if(.@val > 0){
                bonus bVariableCastrate,.@val * -1;
              }
",
            [1260063] = @"        Scripts:
          - Amount: 2
            Script: |
              .@val = getupgrade_rune() / 3;
              if(.@val > 0){
                bonus bPow,.@val;
                bonus bCon,.@val;
                bonus bSpl,.@val;
                bonus bCrt,.@val;
                bonus bPAtk,.@val * 3;
                bonus bSMatk,.@val * 3;
              }
          - Amount: 3
            Script: |
              bonus bAspdRate,5;
              .@val = getupgrade_rune() / 3;
              if(.@val > 0){
                bonus bDelayrate,.@val * -1;
              }
",
            [1260064] = @"        Scripts:
          - Amount: 2
            Script: |
              bonus bHit,50;
              .@val = getupgrade_rune() / 3;
              if(.@val > 0){
                bonus bHit,.@val * 4;
              }
          - Amount: 3
            Script: |
              bonus bCritical,4;
              .@val = getupgrade_rune() / 3;
              if(.@val > 0){
                bonus bCritical,.@val;
              }
",
            [1260065] = @"        Scripts:
          - Amount: 2
            Script: |
              bonus bAtkRate,5;
              bonus bLongAtkRate,5;
          - Amount: 3
            Script: |
              bonus bAtkRate,5;
              .@val = getupgrade_rune() / 3;
              if(.@val > 0){
                bonus bAtkRate,.@val;
              }
",
            [1260066] = @"        Scripts:
          - Amount: 2
            Script: |
              bonus bCritical,3;
          - Amount: 3
            Script: |
              bonus2 bMagicAddEle,Ele_Fire,3;
              bonus2 bMagicAddEle,Ele_Wind,3;
              bonus2 bMagicAddEle,Ele_Earth,3;
          - Amount: 4
            Script: |
              bonus bCritical,5;
              bonus2 bMagicAddEle,Ele_Fire,7;
              bonus2 bMagicAddEle,Ele_Wind,7;
              bonus2 bMagicAddEle,Ele_Earth,7;
",
            // ── Event ───────────────────────────────────────────────────────
            [1260013] = @"        Scripts:
          - Amount: 2
            Script: |
              .@val = getupgrade_rune() / 3;
              if(.@val > 0){
                bonus bBaseAtk,.@val;
                bonus bMatk,.@val;
              }
          - Amount: 4
            Script: |
              bonus bBaseAtk,10;
              bonus bMatk,10;
",
            [1260034] = @"        Scripts:
          - Amount: 2
            Script: |
              .@val = getupgrade_rune() / 3;
              if(.@val > 0){
                bonus bBaseAtk,.@val;
                bonus bMatk,.@val;
              }
          - Amount: 4
            Script: |
              bonus bBaseAtk,10;
              bonus bMatk,10;
          - Amount: 5
            Script: |
              .@val = getupgrade_rune() / 5;
              if(.@val > 0){
                bonus bAspdRate,.@val;
                bonus bCritical,.@val;
              }
          - Amount: 6
            Script: |
              bonus bMaxHP,1000;
              bonus bMaxSP,500;
              .@val = getupgrade_rune() / 3;
              if(.@val > 0){
                bonus bMaxHP,.@val * 100;
                bonus bMaxSP,.@val * 10;
              }
",
            [1260035] = @"        Scripts:
          - Amount: 2
            Script: |
              bonus bBaseAtk,10;
              .@val = getupgrade_rune() / 3;
              if(.@val > 0){
                bonus bBaseAtk,.@val;
              }
          - Amount: 3
            Script: |
              bonus bMaxHPrate,3;
          - Amount: 4
            Script: |
              bonus bSkillUseSPrate,-2;
          - Amount: 6
            Script: |
              bonus bStr,2; bonus bAgi,2; bonus bVit,2;
              bonus bInt,2; bonus bDex,2; bonus bLuk,2;
              .@val = getupgrade_rune() / 5;
              if(.@val > 0){
                bonus bStr,.@val; bonus bAgi,.@val; bonus bVit,.@val;
                bonus bInt,.@val; bonus bDex,.@val; bonus bLuk,.@val;
              }
",
            [1260036] = @"        Scripts:
          - Amount: 2
            Script: |
              bonus bMatk,10;
              .@val = getupgrade_rune() / 3;
              if(.@val > 0){
                bonus bMatk,.@val;
              }
          - Amount: 3
            Script: |
              bonus bMaxHPrate,3;
          - Amount: 4
            Script: |
              bonus bSkillUseSPrate,-2;
          - Amount: 6
            Script: |
              bonus bStr,2; bonus bAgi,2; bonus bVit,2;
              bonus bInt,2; bonus bDex,2; bonus bLuk,2;
              .@val = getupgrade_rune() / 5;
              if(.@val > 0){
                bonus bStr,.@val; bonus bAgi,.@val; bonus bVit,.@val;
                bonus bInt,.@val; bonus bDex,.@val; bonus bLuk,.@val;
              }
",
        };
    }
}
