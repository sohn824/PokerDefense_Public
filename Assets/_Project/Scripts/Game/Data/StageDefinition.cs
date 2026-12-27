using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Serialization;

namespace PokerDefense.Game
{
    /**
     * StageDefinition
     *
     * 한 Run의 진행 설정을 담는 ScriptableObject (Data/Stage_1.asset)
     * 담는 값 - 시작 라이프, 웨이브 순서, 난이도 급상승 웨이브, 라이프 위험 기준
     */
    [CreateAssetMenu(menuName = "PokerDefense/Stage Definition", fileName = "Stage_")]
    public sealed class StageDefinition : ScriptableObject
    {
        // Run을 시작할 때의 라이프
        [SerializeField] int startingLife = 15;

        [Tooltip("라이프가 이 값 이하면 위험으로 보고 화면 가장자리를 붉게 물들임")]
        [FormerlySerializedAs("maxLifeDamagePerWave")]
        [SerializeField] int dangerLife = 3;

        // 진행할 웨이브 목록
        // 배열 순서가 곧 진행 순서이고, StageContext가 WaveIndex 번째 웨이브를 꺼내 씀
        [SerializeField] WaveDefinition[] waves;

        [Tooltip("난이도가 급격히 오르기 시작하는 웨이브 번호 (바로 앞 웨이브의 결과 화면과 이 웨이브 시작 때 경고함)\n0이면 경고 없음")]
        [SerializeField] int surgeWave;

        public int StartingLife => startingLife;
        public int DangerLife => dangerLife;
        public IReadOnlyList<WaveDefinition> Waves => waves;
        public int SurgeWave => surgeWave > 1 && surgeWave <= waves.Length ? surgeWave : 0;

        // 튜토리얼과 대전 판의 정의 - source의 앞 waveCount웨이브만 쓰고 라이프는 life로 시작함 (에셋으로 저장하지 않음)
        // hpScales - 웨이브마다 적 체력에 더 곱할 배율 (없으면 그대로)
        public static StageDefinition CreateShort(StageDefinition source, int waveCount, int life, float[] hpScales = null)
        {
            if (source == null)
            {
                throw new System.ArgumentNullException(nameof(source));
            }

            if (waveCount < 1 || waveCount > source.waves.Length)
            {
                throw new System.ArgumentOutOfRangeException(nameof(waveCount), $"웨이브 수는 1~{source.waves.Length}이어야 함: {waveCount}");
            }

            StageDefinition shortened = CreateInstance<StageDefinition>();
            shortened.name = source.name + "_Short";
            shortened.startingLife = life;
            shortened.dangerLife = source.dangerLife;
            shortened.waves = new WaveDefinition[waveCount];
            for (int i = 0; i < waveCount; i++)
            {
                shortened.waves[i] = hpScales == null ? source.waves[i] : WaveDefinition.CreateScaled(source.waves[i], hpScales[i]);
            }

            shortened.surgeWave = 0;
            return shortened;
        }
    }
}
