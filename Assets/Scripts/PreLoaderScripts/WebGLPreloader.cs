using UnityEngine;
using UnityEngine.UI;
using UnityEngine.SceneManagement;
using System.Collections;

public class WebGLPreloader : MonoBehaviour
{
    [Header("UI Elements")]
    public Slider loadingBar;

    [Header("Scene Routing")]
    public string nextSceneName = "MainMenu";

    IEnumerator Start()
    {
        if (loadingBar != null) loadingBar.value = 0f;

        // Run initial hardware guesstimate & live GPU benchmark while keeping the DVD logo bouncing smoothly
        bool benchmarkDone = false;
        float benchmarkProgress = 0f;
        StartCoroutine(RunBenchmarkWrapper(
            p => benchmarkProgress = p,
            () => benchmarkDone = true));

        LoadingScreenAnimator animator = FindObjectOfType<LoadingScreenAnimator>();
        float fallbackTimer = 0f;
        while (!benchmarkDone || (animator != null ? !animator.minimumAnimationFinished : fallbackTimer < 1f))
        {
            fallbackTimer += Time.unscaledDeltaTime;
            if (loadingBar != null)
            {
                loadingBar.value = Mathf.Clamp01(benchmarkProgress * 0.25f);
            }
            yield return null;
        }

        // Stream the big scene natively in the background after initial quality/resolution is finalized
        AsyncOperation asyncLoad = SceneManager.LoadSceneAsync(nextSceneName);
        asyncLoad.allowSceneActivation = false;

        while (!asyncLoad.isDone)
        {
            float progress = Mathf.Clamp01(asyncLoad.progress / 0.9f);

            if (loadingBar != null)
            {
                loadingBar.value = 0.25f + progress * 0.75f;
            }

            if (asyncLoad.progress >= 0.9f)
            {
                asyncLoad.allowSceneActivation = true;
            }

            yield return null;
        }
    }

    private IEnumerator RunBenchmarkWrapper(System.Action<float> onProgress, System.Action onComplete)
    {
        yield return GlobalQualitySettings.RunStartupBenchmarkCoroutine(onProgress);
        onComplete?.Invoke();
    }
}