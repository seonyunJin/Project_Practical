using System;
using System.Collections;
using UnityEngine;

/// <summary>
/// 플레이어 턴과 적 턴을 번갈아 진행한다. (턴 진행만 관리)
/// 플레이어 턴: 버튼으로 동작을 고르면 애니메이션이 끝나고 IDLE 상태로 돌아온 뒤 턴 종료.
/// 적 턴: 적 행동은 아직 없음. 임시로 정해진 시간(기본 5초) 동안 대기 후 종료된다.
///
/// IDLE 판정: Animator 상태에 붙은 Tag로 판단한다.
/// 기본(basic), slash, pierce, hugedelay 등 IDLE 상태가 몇 개든 모두 같은 Tag를 달면 된다.
/// </summary>
public class TurnManager : MonoBehaviour
{
    public enum TurnState
    {
        None,
        PlayerTurn,     // 플레이어 입력 대기
        PlayerActing,   // 플레이어 애니메이션 재생 중
        EnemyTurn,      // 적 턴
    }

    [Header("턴 종료 후 대기")]
    [Tooltip("플레이어 턴이 끝난 뒤 적 턴이 시작되기 전까지 대기 시간(초)")]
    [Min(0f)]
    [SerializeField] private float playerTurnEndDelay = 0f;

    [Tooltip("적 턴이 끝난 뒤 플레이어 턴이 시작되기 전까지 대기 시간(초)")]
    [Min(0f)]
    [SerializeField] private float enemyTurnEndDelay = 0f;

    [Header("적 턴 (임시)")]
    [Tooltip("임시: 적 턴 유지 시간(초). 적 행동 시스템이 추가되면 제거한다")]
    [SerializeField] private float tempEnemyTurnDuration = 5f;

    [Header("IDLE 판정")]
    [Tooltip("IDLE 상태로 취급할 Animator 상태의 Tag. Animator 창에서 IDLE 상태마다 이 Tag를 지정한다")]
    [SerializeField] private string idleTag = "Idle";

    [Header("애니메이션 대기")]
    [Tooltip("트리거를 보낸 뒤 이 시간(초) 안에 애니메이션이 시작되지 않으면 실패로 보고 턴을 넘긴다")]
    [SerializeField] private float animationStartTimeout = 1f;

    [Tooltip("트리거를 보낸 뒤 애니메이션 시작까지 이 시간(초)보다 오래 걸리면 경고한다. " +
             "IDLE → 동작 전환에 Has Exit Time이 켜져 있는 실수를 찾기 위한 값")]
    [Min(0f)]
    [SerializeField] private float slowStartWarningTime = 0.1f;

    public TurnState State { get; private set; } = TurnState.None;

    /// <summary>
    /// 턴이 시작될 때 호출된다. (PlayerTurn 또는 EnemyTurn)
    /// UI·사운드 등은 이 이벤트를 받아서 반응한다. TurnManager는 UI를 직접 다루지 않는다.
    /// </summary>
    public event Action<TurnState> TurnStarted;

    private void Start()
    {
        StartPlayerTurn();
    }

    /// <summary>
    /// 플레이어 동작 요청. 플레이어 턴이면서 대상이 IDLE 상태일 때만 받아들인다.
    /// 조건이 안 맞거나 설정이 잘못되었으면 무시하고 false를 돌려준다. (턴은 넘어가지 않음)
    /// </summary>
    public bool TryPlayerAction(Animator actor, string triggerName)
    {
        if (State != TurnState.PlayerTurn)
        {
            Debug.Log($"[Turn] 플레이어 턴이 아니라서 입력을 무시했습니다. (현재: {State})", this);
            return false;
        }

        if (actor == null)
        {
            Debug.LogWarning("[Turn] 플레이어 동작 대상(Animator)이 지정되지 않았습니다.", this);
            return false;
        }

        if (!IsIdle(actor))
        {
            Debug.Log($"[Turn] '{actor.name}'가 IDLE 상태(Tag '{idleTag}')가 아니라서 입력을 무시했습니다.", actor);
            return false;
        }

        if (!HasTrigger(actor, Animator.StringToHash(triggerName)))
        {
            Debug.LogWarning($"[Turn] '{actor.name}'의 Animator에 Trigger '{triggerName}'가 없습니다.", actor);
            return false;
        }

        StartCoroutine(PlayerActionRoutine(actor, triggerName));
        return true;
    }

    /// <summary>
    /// 전환 중이 아니고, 현재 상태에 IDLE Tag가 붙어 있으면 IDLE로 본다.
    /// </summary>
    public bool IsIdle(Animator animator)
    {
        return animator != null
            && !animator.IsInTransition(0)
            && animator.GetCurrentAnimatorStateInfo(0).IsTag(idleTag);
    }

    private void StartPlayerTurn()
    {
        State = TurnState.PlayerTurn;
        Debug.Log("[Turn] 플레이어 턴 시작", this);
        TurnStarted?.Invoke(State);
    }

    private IEnumerator PlayerActionRoutine(Animator actor, string triggerName)
    {
        State = TurnState.PlayerActing;
        yield return PlayAndWait(actor, triggerName);
        Debug.Log("[Turn] 플레이어 턴 종료", this);
        yield return WaitDelay(playerTurnEndDelay);

        yield return EnemyTurnRoutine();
        yield return WaitDelay(enemyTurnEndDelay);

        StartPlayerTurn();
    }

    private IEnumerator EnemyTurnRoutine()
    {
        State = TurnState.EnemyTurn;
        Debug.Log("[Turn] 적 턴 시작", this);
        TurnStarted?.Invoke(State);

        // TODO(임시): 적 행동 시스템이 추가되면 이 대기를 없애고 "적 행동 실행 후 종료 대기"로 바꾼다.
        yield return new WaitForSeconds(tempEnemyTurnDuration);

        Debug.Log("[Turn] 적 턴 종료", this);
    }

    /// <summary>
    /// 트리거를 보내고, IDLE에서 벗어났다가 다시 IDLE 상태(어느 IDLE이든)로 돌아올 때까지 기다린다.
    /// </summary>
    private IEnumerator PlayAndWait(Animator animator, string triggerName)
    {
        if (animator == null)
        {
            Debug.LogWarning("[Turn] Animator가 지정되지 않아 애니메이션을 건너뜁니다.", this);
            yield break;
        }

        int triggerHash = Animator.StringToHash(triggerName);
        if (!HasTrigger(animator, triggerHash))
        {
            Debug.LogWarning($"[Turn] '{animator.name}'의 Animator에 Trigger '{triggerName}'가 없어 건너뜁니다.", animator);
            yield break;
        }

        // IDLE이 아닌 상태에서 시작하면 끝을 판정할 수 없어 무한 대기가 되므로 건너뛴다.
        if (!IsIdle(animator))
        {
            Debug.LogWarning($"[Turn] '{animator.name}'가 IDLE 상태(Tag '{idleTag}')가 아니라서 '{triggerName}'를 건너뜁니다.", animator);
            yield break;
        }

        animator.SetTrigger(triggerHash);

        // 1) 애니메이션이 시작될 때까지 (IDLE에서 벗어나는 전환이 시작될 때까지)
        float elapsed = 0f;
        while (IsIdle(animator))
        {
            elapsed += Time.deltaTime;
            if (elapsed >= animationStartTimeout)
            {
                Debug.LogWarning($"[Turn] '{animator.name}'의 '{triggerName}' 애니메이션이 {animationStartTimeout}초 안에 시작되지 않았습니다. " +
                                 "IDLE 상태에서 이 트리거로 가는 전환이 있는지, Has Exit Time이 켜져 있지 않은지 확인하세요.", animator);
                animator.ResetTrigger(triggerHash);
                yield break;
            }
            yield return null;
        }

        // 시작이 늦었으면 Has Exit Time 설정 실수일 가능성이 높으므로 경고한다.
        if (elapsed > slowStartWarningTime)
        {
            Debug.LogWarning($"[Turn] '{animator.name}'의 '{triggerName}' 애니메이션 시작이 {elapsed:0.00}초 늦었습니다. " +
                             "IDLE → 동작 전환에 Has Exit Time이 켜져 있는지 확인하세요.", animator);
        }

        // 2) 다시 IDLE 상태로 돌아와 전환까지 끝날 때까지
        while (!IsIdle(animator))
        {
            yield return null;
        }
    }

    private static IEnumerator WaitDelay(float seconds)
    {
        if (seconds > 0f)
        {
            yield return new WaitForSeconds(seconds);
        }
    }

    private static bool HasTrigger(Animator animator, int hash)
    {
        foreach (AnimatorControllerParameter parameter in animator.parameters)
        {
            if (parameter.nameHash == hash && parameter.type == AnimatorControllerParameterType.Trigger)
            {
                return true;
            }
        }
        return false;
    }
}
