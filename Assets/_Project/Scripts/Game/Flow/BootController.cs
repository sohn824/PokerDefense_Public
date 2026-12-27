using PokerDefense.UI;
using UnityEngine;

namespace PokerDefense.Game
{
    /**
     * BootController
     *
     * Boot 씬에서 Title 씬으로 바로 넘김
     * 실행 시 한 번만 필요한 초기화를 넣을 자리
     */
    public sealed class BootController : MonoBehaviour
    {
        void Start()
        {
            // PC와 모바일 모두 최대 60FPS로 맞춤 (모바일은 정하지 않으면 30FPS로 돌아감)
            // 수직 동기화가 켜져 있으면 이 값이 무시되고 모니터 주사율을 따르므로, PC Quality 설정에서 꺼 둠
            Application.targetFrameRate = 60;
            // PC는 저장된 화면 모드(전체화면·창)로 해상도를 맞춤
            DisplayPreferences.Apply();
            GameSession.Load(GameSession.TitleScene);
        }
    }
}
