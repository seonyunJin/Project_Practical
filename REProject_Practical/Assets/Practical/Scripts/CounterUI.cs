using System;
using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// 반격 판정 슬라이더 UI. (기사의 반격 증강에서 쓴다)
/// 1. Begin을 호출하면 게임 시간을 멈추고(Time.timeScale = 0) 패널을 띄운다.
/// 2. 표시기가 정해진 시간(실제 시간 기준) 동안 바의 왼쪽 끝에서 오른쪽 끝까지 이동한다.
///    성공 구간은 바 위의 랜덤한 위치에 놓인다. (폭과 시작 위치 범위는 Begin에 넘긴 값)
/// 3. 스페이스바 또는 마우스 왼쪽 클릭을 누르면 즉시 패널을 숨기고, 표시기가 성공 구간 안이면 성공, 아니면 실패다.
///    끝까지 누르지 않으면 실패다. 공격 한 번에 입력 기회는 한 번이다.
/// 4. 판정이 끝나면 게임 시간을 되돌린 뒤 결과를 콜백으로 알린다.
/// 슬라이더는 애니메이션과 관계없는 순수한 타이밍 UI다. (시간이 멈춰 있으므로 애니메이션은 진행되지 않는다)
///
/// 씬 배치: 항상 켜져 있는 오브젝트에 붙이고, 패널(꺼 둠)과 바·성공 구간·표시기를 연결한다.
///  - 성공 구간과 표시기는 바의 자식이어야 한다. 코드는 앵커의 x 값으로 위치를 정한다.
/// </summary>
public class CounterUI : MonoBehaviour
{
    [Tooltip("판정 중에만 켜는 패널 (바·성공 구간·표시기의 부모)")]
    [SerializeField] private GameObject panel;

    [Tooltip("슬라이더 바. 성공 구간과 표시기는 이 바의 자식이어야 한다")]
    [SerializeField] private RectTransform bar;

    [Tooltip("성공 구간 (바의 자식). 앵커 x로 시작·끝 위치를 정한다")]
    [SerializeField] private RectTransform zone;

    [Tooltip("세모 표시기 (바의 자식). 앵커 x로 바 위의 위치를 정한다")]
    [SerializeField] private RectTransform indicator;

    /// <summary>판정이 진행 중인지</summary>
    public bool IsRunning { get; private set; }

    private float previousTimeScale = 1f;
    private Action<bool> onJudged;
    private Coroutine routine;

    private void Awake()
    {
        if (panel == null || bar == null || zone == null || indicator == null)
        {
            Debug.LogWarning($"[CounterUI] '{name}'에 패널·바·성공 구간·표시기 중 연결되지 않은 것이 있습니다.", this);
        }

        if (panel != null)
        {
            panel.SetActive(false);
        }
    }

    private void OnDisable()
    {
        // 판정 중에 꺼지면 멈춘 게임 시간이 그대로 남지 않게 되돌린다. (결과는 알리지 않는다)
        if (IsRunning)
        {
            Debug.LogWarning($"[CounterUI] 판정 중에 '{name}'가 꺼져 게임 시간을 되돌립니다. 반격 결과는 처리되지 않습니다.", this);
            EndJudge();
        }
    }

    /// <summary>
    /// 판정을 시작한다. 이미 진행 중이면 무시하고 false를 돌려준다.
    /// duration: 표시기가 끝까지 가는 시간(초, 실제 시간), zoneWidth: 성공 구간 폭(바 전체 = 1),
    /// zoneStartMin~zoneStartMax: 성공 구간 시작 위치의 랜덤 범위(바 전체 = 1),
    /// judged: 판정 결과(성공 true)를 받는 콜백. 게임 시간을 되돌린 뒤 호출된다.
    /// </summary>
    public bool Begin(float duration, float zoneWidth, float zoneStartMin, float zoneStartMax, Action<bool> judged)
    {
        if (IsRunning)
        {
            Debug.LogWarning("[CounterUI] 이미 반격 판정이 진행 중이라 새 판정을 시작하지 않았습니다.", this);
            return false;
        }

        float zoneStart = UnityEngine.Random.Range(Mathf.Min(zoneStartMin, zoneStartMax), Mathf.Max(zoneStartMin, zoneStartMax));
        float zoneEnd = Mathf.Min(1f, zoneStart + zoneWidth);

        if (zone != null)
        {
            zone.anchorMin = new Vector2(zoneStart, zone.anchorMin.y);
            zone.anchorMax = new Vector2(zoneEnd, zone.anchorMax.y);
            zone.offsetMin = new Vector2(0f, zone.offsetMin.y);
            zone.offsetMax = new Vector2(0f, zone.offsetMax.y);
        }
        SetIndicator(0f);

        onJudged = judged;
        IsRunning = true;
        previousTimeScale = Time.timeScale;
        Time.timeScale = 0f;

        if (panel != null)
        {
            panel.SetActive(true);
        }

        Debug.Log($"[CounterUI] 반격 판정 시작 (게임 시간 정지, 표시기 {duration}초, 성공 구간 {zoneStart:P0}~{zoneEnd:P0})", this);
        routine = StartCoroutine(JudgeRoutine(Mathf.Max(0.01f, duration), zoneStart, zoneEnd));
        return true;
    }

    /// <summary>표시기를 움직이며 입력을 기다린다. 입력하거나 끝까지 가면 판정한다.</summary>
    private IEnumerator JudgeRoutine(float duration, float zoneStart, float zoneEnd)
    {
        float progress = 0f;
        while (progress < 1f)
        {
            // 게임 시간이 멈춰 있으므로 실제 시간으로 진행한다.
            progress = Mathf.Min(1f, progress + Time.unscaledDeltaTime / duration);
            SetIndicator(progress);

            if (WasInputPressed())
            {
                bool success = progress >= zoneStart && progress <= zoneEnd;
                Debug.Log($"[CounterUI] 입력 위치 {progress:P0} → 반격 {(success ? "성공" : "실패")}", this);
                Finish(success);
                yield break;
            }
            yield return null;
        }

        Debug.Log("[CounterUI] 입력 없이 표시기가 끝까지 가서 반격 실패", this);
        Finish(false);
    }

    /// <summary>스페이스바 또는 마우스 왼쪽 버튼을 이번 프레임에 눌렀는지</summary>
    private static bool WasInputPressed()
    {
        bool space = Keyboard.current != null && Keyboard.current.spaceKey.wasPressedThisFrame;
        bool click = Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame;
        return space || click;
    }

    /// <summary>표시기를 바 위의 위치(0 = 왼쪽 끝, 1 = 오른쪽 끝)로 옮긴다.</summary>
    private void SetIndicator(float progress)
    {
        if (indicator == null)
        {
            return;
        }

        indicator.anchorMin = new Vector2(progress, indicator.anchorMin.y);
        indicator.anchorMax = new Vector2(progress, indicator.anchorMax.y);
        indicator.anchoredPosition = new Vector2(0f, indicator.anchoredPosition.y);
    }

    /// <summary>패널을 숨기고 게임 시간을 되돌린 뒤 결과를 알린다.</summary>
    private void Finish(bool success)
    {
        Action<bool> callback = onJudged;
        EndJudge();
        callback?.Invoke(success);
    }

    /// <summary>판정 상태를 정리한다. (패널 숨김, 게임 시간 복구)</summary>
    private void EndJudge()
    {
        if (routine != null)
        {
            StopCoroutine(routine);
            routine = null;
        }

        IsRunning = false;
        onJudged = null;
        Time.timeScale = previousTimeScale;

        if (panel != null)
        {
            panel.SetActive(false);
        }
    }
}
