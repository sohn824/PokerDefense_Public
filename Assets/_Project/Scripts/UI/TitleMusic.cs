using PokerDefense.Game;
using UnityEngine;

namespace PokerDefense.UI
{
    /**
     * TitleMusic
     *
     * 타이틀 화면 BGM을 반복 재생하는 클래스
     * 옵션에서 바꾼 음량을 바로 반영함
     * 다른 씬으로 넘어갈 때는 씬이 바뀐 뒤에도 남아 서서히 줄어든 다음 사라짐
     */
    [RequireComponent(typeof(AudioSource))]
    public sealed class TitleMusic : MonoBehaviour
    {
        // 처음 켤 때 갑자기 크게 나오지 않도록 서서히 키움
        const float FadeInSeconds = 1.5f;
        const float FadeOutSeconds = 1f;

        [SerializeField, Range(0f, 1f)] float volume = 0.25f;

        AudioSource source;
        float fade;
        bool leaving;

        void Awake()
        {
            source = GetComponent<AudioSource>();
            source.playOnAwake = false;
            source.loop = true;
            source.spatialBlend = 0f;
            source.volume = 0f;
            source.Play();
        }

        void Update()
        {
            if (leaving == false && GameSession.IsLoading)
            {
                leaving = true;
                DontDestroyOnLoad(gameObject);
            }

            if (leaving)
            {
                fade = Mathf.MoveTowards(fade, 0f, Time.unscaledDeltaTime / FadeOutSeconds);

                if (fade <= 0f)
                {
                    Destroy(gameObject);
                    return;
                }
            }
            else
            {
                fade = Mathf.MoveTowards(fade, 1f, Time.unscaledDeltaTime / FadeInSeconds);
            }

            source.volume = volume * fade * AudioPreferences.MusicGain;
        }
    }
}
