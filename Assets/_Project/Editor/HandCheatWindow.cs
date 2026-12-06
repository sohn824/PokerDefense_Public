using System.Linq;
using PokerDefense.Game;
using PokerDefense.Poker;
using PokerDefense.UI;
using UnityEditor;
using UnityEngine;

namespace PokerDefense.EditorTools
{
    /**
     * HandCheatWindow
     *
     * 원하는 족보로 손패를 바꾸는 에디터 창 (개발 전용)
     * 손패만 바꾸며 라운드는 다시 열지 않음
     * 바꾼 뒤에는 평소대로 손패 확정을 눌러 소환
     * 족보로 나오지 않는 조합 유닛은 창 아래에 따로 두고, 고르면 손패와 상관없이 바로 배치 단계로 넘어감
     * 조합 유닛 버튼은 희귀도가 낮은 것부터 나열함 (같은 희귀도는 조합표 순서)
     */
    public sealed class HandCheatWindow : EditorWindow
    {
        HandUnitTable unitTable;
        Vector2 scroll;
        Vector2 combinationScroll;
        float headerBottom = 60f;

        [MenuItem("DevMode/족보 소환")]
        static void Open()
        {
            GetWindow<HandCheatWindow>("족보 소환").minSize = new Vector2(300f, 420f);
        }

        void Update()
        {
            // OnGUI는 입력이 없으면 호출되지 않으므로 단계가 바뀌면 직접 다시 그림
            if (Application.isPlaying)
            {
                Repaint();
            }
        }

        void OnGUI()
        {
            RoundController round = FindAnyObjectByType<RoundController>();
            string blocked = BlockedReason(round);

            EditorGUILayout.LabelField("족보를 고르면 손패가 그 5장으로 바뀜", EditorStyles.wordWrappedLabel);
            EditorGUILayout.Space();

            if (blocked != null)
            {
                EditorGUILayout.HelpBox(blocked, MessageType.Info);
            }

            // 머리글 아래 남은 높이를 족보 목록과 조합 목록이 반씩 나눔 (머리글 높이는 지난 Repaint 값)
            if (Event.current.type == EventType.Repaint)
            {
                headerBottom = GUILayoutUtility.GetLastRect().yMax;
            }
            float half = Mathf.Max(80f, (position.height - headerBottom) / 2f - 4f);

            using (new EditorGUI.DisabledScope(blocked != null))
            using (EditorGUILayout.ScrollViewScope view = new EditorGUILayout.ScrollViewScope(scroll, GUILayout.Height(half)))
            {
                scroll = view.scrollPosition;

                foreach (HandCategory category in HandCheatTable.Order)
                {
                    if (GUILayout.Button(Label(category), GUILayout.Height(24f)))
                    {
                        round.DevForceHand(HandCheatTable.HandFor(category));
                    }
                }
            }

            DrawCombinations(round);
        }

        // 창 아래에 따로 두는 조합 유닛 소환 버튼
        // 교체 단계면 손패를 그대로 확정해 배치 단계로 넘긴 뒤 배치 대기 유닛을 조합 유닛으로 바꿈
        void DrawCombinations(RoundController round)
        {
            HandUnitTable table = Table();
            if (table == null || table.Combinations.Count == 0)
            {
                return;
            }

            PlacementController placement = Application.isPlaying ? FindAnyObjectByType<PlacementController>() : null;
            string blocked = round == null || placement == null ? "플레이 중인 Game 씬에서만 쓸 수 있습니다."
                : round.CanForceHand == false && placement.CanDevSummon == false ? "교체 단계나 전투 전 배치 단계에서만 소환할 수 있습니다."
                : GameSession.IsPaused ? "일시정지 중에는 소환할 수 없습니다."
                : null;

            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox, GUILayout.ExpandHeight(true)))
            {
                EditorGUILayout.LabelField("조합 유닛 (손패와 상관없이 바로 배치)", EditorStyles.boldLabel);

                if (blocked != null)
                {
                    EditorGUILayout.HelpBox(blocked, MessageType.Info);
                }

                using (new EditorGUI.DisabledScope(blocked != null))
                using (EditorGUILayout.ScrollViewScope view = new EditorGUILayout.ScrollViewScope(combinationScroll))
                {
                    combinationScroll = view.scrollPosition;

                    // 높이 옵션을 주지 않아야 레이아웃이 실제 버튼 폭으로 줄바꿈 높이를 계산함
                    // 한 줄일 때 위 족보 버튼(24)과 비슷하도록 위아래 여백을 늘림
                    var buttonStyle = new GUIStyle(GUI.skin.button) { wordWrap = true, fixedHeight = 0f };
                    RectOffset padding = buttonStyle.padding;
                    buttonStyle.padding = new RectOffset(padding.left, padding.right, padding.top + 2, padding.bottom + 2);
                    foreach (HandUnitTable.Combination recipe in table.Combinations.OrderBy(c => c.result == null ? UnitRarity.Common : c.result.Rarity))
                    {
                        if (recipe.result == null) continue;
                        string label = $"{recipe.result.DisplayName} ({HandUnitTable.Combination.MaterialLabel(recipe.first)} + {HandUnitTable.Combination.MaterialLabel(recipe.second)})";
                        if (GUILayout.Button(label, buttonStyle))
                        {
                            SummonCombination(round, placement, recipe.result);
                        }
                    }
                }
            }
        }

        static void SummonCombination(RoundController round, PlacementController placement, UnitDefinition unit)
        {
            if (round.Phase == RoundPhase.Exchange)
            {
                round.ConfirmHand();
            }

            if (placement.CanDevSummon)
            {
                placement.DevSummon(unit);
            }
        }

        // 버튼을 누를 수 없는 이유를 문자열로 반환
        // 누를 수 있는 상태면 null 반환
        static string BlockedReason(RoundController round)
        {
            if (Application.isPlaying == false)
            {
                return "플레이 중에만 쓸 수 있습니다.";
            }

            if (round == null)
            {
                return "씬에서 RoundController를 찾지 못했습니다. Game 씬인지 확인해주세요.";
            }

            if (round.CanForceHand == false)
            {
                return $"교체 단계에서만 바꿀 수 있습니다. 지금은 {round.Phase}입니다.";
            }

            return null;
        }

        // 어떤 유닛이 소환되는지 같이 보여줌 (유닛 이름은 HandUnitTable에서 읽어 데이터와 어긋나지 않도록 함)
        string Label(HandCategory category)
        {
            string hand = HandCategoryNames.Of(category);
            UnitDefinition unit = UnitFor(category);

            return unit == null ? hand : $"{hand}  →  {unit.DisplayName}";
        }

        UnitDefinition UnitFor(HandCategory category)
        {
            if (Table() == null)
            {
                return null;
            }

            try
            {
                return unitTable.GetDefinition(category);
            }
            catch (System.InvalidOperationException)
            {
                return null;
            }
        }

        // 프로젝트의 HandUnitTable 에셋 (처음 한 번만 찾음, 없으면 null)
        HandUnitTable Table()
        {
            if (unitTable == null)
            {
                string[] found = AssetDatabase.FindAssets($"t:{nameof(HandUnitTable)}");

                if (found.Length == 0)
                {
                    return null;
                }

                unitTable = AssetDatabase.LoadAssetAtPath<HandUnitTable>(
                    AssetDatabase.GUIDToAssetPath(found[0]));
            }

            return unitTable;
        }
    }
}
