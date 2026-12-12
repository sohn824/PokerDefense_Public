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
            // 모바일은 목표 FPS를 정하지 않으면 30FPS로 돌아가므로 60으로 맞춤
            // PC는 Quality 설정의 수직 동기화가 우선해 이 값을 쓰지 않음
            Application.targetFrameRate = 60;
            // PC는 저장된 화면 모드(전체화면·창)로 해상도를 맞춤
            DisplayPreferences.Apply();
            GameSession.Load(GameSession.TitleScene);
        }
    }
}
