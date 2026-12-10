using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 플레이어 턴과 적 턴을 번갈아 진행한다. (턴 진행만 관리)
/// 플레이어 턴: 버튼으로 행동을 고르면, 재생 중인 애니메이션(공격·피격)이 모두 끝난 뒤 턴 종료.
/// 적 턴: 턴 알림이 끝날 때까지 기다린 뒤 적이 행동하고, 재생 중인 애니메이션(공격·피격)이 모두 끝난 뒤 턴 종료.
///
/// 애니메이션 종료 판정: 각 캐릭터가 애니메이션을 시작할 때 NotifyAnimationStarted,
/// 끝날 때 NotifyAnimationFinished로 알린다. TurnManager는 재생 중인 수만 세고, 0이 되면 턴을 넘긴다.
/// (공격자·피격자 중 누가 먼저 끝나든 상관없다)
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
        PlayerActing,   // 플레이어 행동 중 (애니메이션 재생 중)
        EnemyTurn,      // 적 턴
    }

    [Header("연결")]
    [Tooltip("씬의 BattleManager (적 턴에 행동할 적과 공격받을 플레이어를 받아 온다)")]
    [SerializeField] private BattleManager battleManager;

    [Tooltip("씬의 UIManager (적 턴에 턴 알림이 끝날 때까지 적 행동을 미룬다)")]
    [SerializeField] private UIManager uiManager;

    [Header("턴 종료 후 대기")]
    [Tooltip("플레이어 턴이 끝난 뒤 적 턴이 시작되기 전까지 대기 시간(초)")]
    [Min(0f)]
    [SerializeField] private float playerTurnEndDelay = 0f;

    [Tooltip("적 턴이 끝난 뒤 플레이어 턴이 시작되기 전까지 대기 시간(초)")]
    [Min(0f)]
    [SerializeField] private float enemyTurnEndDelay = 0f;

    [Header("IDLE 판정")]
    [Tooltip("IDLE 상태로 취급할 Animator 상태의 Tag. Animator 창에서 IDLE 상태마다 이 Tag를 지정한다")]
    [SerializeField] private string idleTag = "Idle";

    [Header("애니메이션 감시")]
    [Tooltip("트리거를 보낸 뒤 이 시간(초) 안에 애니메이션이 시작되지 않으면 끝난 것으로 본다")]
    [SerializeField] private float animationStartTimeout = 1f;

    [Tooltip("트리거를 보낸 뒤 애니메이션 시작까지 이 시간(초)보다 오래 걸리면 경고한다. " +
             "IDLE → 동작 전환에 Has Exit Time이 켜져 있는 실수를 찾기 위한 값")]
    [Min(0f)]
    [SerializeField] private float slowStartWarningTime = 0.1f;

    public TurnState State { get; private set; } = TurnState.None;
    public float AnimationStartTimeout => animationStartTimeout;
    public float SlowStartWarningTime => slowStartWarningTime;

    /// <summary>지금 재생 중인(끝났다는 알림이 아직 오지 않은) 애니메이션 수.</summary>
    private int runningAnimations;

    /// <summary>턴 종료 확인 요청: 어느 턴이 끝날 때 무엇을 실행할지. 실행하면 목록에서 지운다. (한 번만)</summary>
    private readonly List<(TurnState turn, Action action)> turnEndChecks = new List<(TurnState, Action)>();

    /// <summary>
    /// 턴이 시작될 때 호출된다. (PlayerTurn 또는 EnemyTurn)
    /// UI·사운드 등은 이 이벤트를 받아서 반응한다. TurnManager는 UI를 직접 다루지 않는다.
    /// </summary>
    public event Action<TurnState> TurnStarted;

    private void Start()
    {
        if (battleManager == null)
        {
            Debug.LogWarning("[Turn] BattleManager가 연결되지 않아 적 턴에 적이 행동할 수 없습니다.", this);
        }

        if (uiManager == null)
        {
            Debug.LogWarning("[Turn] UIManager가 연결되지 않아 적 턴 알림을 기다리지 않고 적이 바로 행동합니다.", this);
        }

        StartPlayerTurn();
    }

    /// <summary>
    /// 플레이어 행동 요청. 플레이어 턴이면서 행동하는 캐릭터가 IDLE 상태일 때만 받아들인다.
    /// 받아들이면 true를 돌려주고, 이후 재생되는 애니메이션이 모두 끝나면 턴을 넘긴다.
    /// 조건이 안 맞으면 무시하고 false를 돌려준다. (턴은 넘어가지 않음)
    /// </summary>
    public bool TryBeginPlayerAction(Character actor)
    {
        if (State != TurnState.PlayerTurn)
        {
            Debug.Log($"[Turn] 플레이어 턴이 아니라서 입력을 무시했습니다. (현재: {State})", this);
            return false;
        }

        if (actor == null || actor.Animator == null)
        {
            Debug.LogWarning("[Turn] 행동할 캐릭터 또는 그 Animator가 지정되지 않았습니다.", this);
            return false;
        }

        if (!IsIdle(actor.Animator))
        {
            Debug.Log($"[Turn] '{actor.name}'가 IDLE 상태(Tag '{idleTag}')가 아니라서 입력을 무시했습니다.", actor);
            return false;
        }

        State = TurnState.PlayerActing;
        StartCoroutine(PlayerActionRoutine());
        return true;
    }

    /// <summary>캐릭터가 애니메이션을 시작할 때 알린다.</summary>
    public void NotifyAnimationStarted(Character character, string animationName)
    {
        runningAnimations++;
        Debug.Log($"[Turn] '{character.name}'의 '{animationName}' 애니메이션 시작 (재생 중 {runningAnimations})", character);
    }

    /// <summary>캐릭터의 애니메이션이 끝났을 때(IDLE로 돌아왔을 때) 알린다.</summary>
    public void NotifyAnimationFinished(Character character, string animationName)
    {
        runningAnimations = Mathf.Max(0, runningAnimations - 1);
        Debug.Log($"[Turn] '{character.name}'의 '{animationName}' 애니메이션 종료 (재생 중 {runningAnimations})", character);
    }

    /// <summary>
    /// 턴 종료 확인 요청. 턴 종료 확인이 필요한 스킬(예: 방어 보호막)이 호출한다.
    /// turn(PlayerTurn 또는 EnemyTurn)이 다음에 끝날 때 action을 한 번 실행하고 요청을 지운다.
    /// </summary>
    public void RequestTurnEndCheck(TurnState turn, Action action)
    {
        if (action == null)
        {
            return;
        }
        turnEndChecks.Add((turn, action));
    }

    /// <summary>턴이 끝날 때 호출한다. 그 턴에 대한 턴 종료 확인 요청을 실행하고 지운다.</summary>
    private void TurnEnd(TurnState endedTurn)
    {
        // 실행 중에 새 요청이 들어와도 안전하도록, 이번에 실행할 요청을 먼저 꺼내 둔다.
        List<Action> actions = new List<Action>();
        for (int i = turnEndChecks.Count - 1; i >= 0; i--)
        {
            if (turnEndChecks[i].turn == endedTurn)
            {
                actions.Insert(0, turnEndChecks[i].action);
                turnEndChecks.RemoveAt(i);
            }
        }

        foreach (Action action in actions)
        {
            action();
        }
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

    private IEnumerator PlayerActionRoutine()
    {
        yield return WaitAnimationsFinished();
        Debug.Log("[Turn] 플레이어 턴 종료", this);
        TurnEnd(TurnState.PlayerTurn);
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

        // 턴 알림이 떠 있는 동안 기다렸다가 적이 행동한다. (알림 시간은 UIManager의 Turn Message Duration)
        while (uiManager != null && uiManager.IsShowingTurnMessage)
        {
            yield return null;
        }

        Monster enemy = battleManager != null ? battleManager.Enemy : null;
        Player player = battleManager != null ? battleManager.Player : null;

        if (enemy == null)
        {
            Debug.LogWarning("[Turn] 행동할 적이 없습니다. BattleManager의 Enemy를 확인하세요.", this);
        }
        else if (enemy.IsDead)
        {
            Debug.Log($"[Turn] '{enemy.name}'가 사망해서 행동하지 않습니다.", this);
        }
        else
        {
            enemy.TakeTurn(player);
        }

        yield return WaitAnimationsFinished();
        Debug.Log("[Turn] 적 턴 종료", this);
        TurnEnd(TurnState.EnemyTurn);
    }

    /// <summary>재생 중인 애니메이션이 모두 끝날 때까지 기다린다.</summary>
    private IEnumerator WaitAnimationsFinished()
    {
        yield return null;
        while (runningAnimations > 0)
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
}
