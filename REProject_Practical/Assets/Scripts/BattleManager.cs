using System;
using UnityEngine;

/// <summary>
/// 전투 정보를 관리하고 승패를 판정한다. 씬의 관리용 오브젝트에 붙인다.
/// 1. 전투 상대(적)와 플레이어 정보를 가진다.
/// 2. 플레이어와 적의 사망 이벤트를 구독한다.
///    - 사망하는 순간(Died): 전투를 끝내고 TurnManager를 꺼서 턴 진행을 멈춘다. 플레이어가 죽으면 패배, 적이 죽으면 승리로 기록한다.
///    - 사망 애니메이션이 끝나면(DeathFinished): 기록한 결과에 따라 Win 또는 Defeat 이벤트로 알린다.
/// 화면 표시(게임 오버, 증강 선택)는 이 이벤트를 받은 UIManager가 한다.
/// </summary>
public class BattleManager : MonoBehaviour
{
    private enum BattleResult
    {
        None,          // 전투 중
        PlayerWin,     // 적 사망
        PlayerDefeat,  // 플레이어 사망
    }

    [Tooltip("이번 전투의 적")]
    [SerializeField] private Monster enemy;

    [Tooltip("이번 전투의 플레이어 (적의 공격은 항상 플레이어가 맞는다)")]
    [SerializeField] private Player player;

    [Tooltip("씬의 TurnManager (전투가 끝나면 오브젝트를 꺼서 턴 진행을 멈춘다)")]
    [SerializeField] private TurnManager turnManager;

    private BattleResult result = BattleResult.None;

    /// <summary>Win 또는 Defeat를 이미 알렸는지 (한 번만 알린다)</summary>
    private bool resultAnnounced;

    public Monster Enemy => enemy;
    public Player Player => player;

    /// <summary>전투가 끝났는지 (누군가 사망했는지)</summary>
    public bool IsBattleOver => result != BattleResult.None;

    /// <summary>승리: 적의 사망 애니메이션이 끝나면 호출된다.</summary>
    public event Action Win;

    /// <summary>패배: 플레이어의 사망 애니메이션이 끝나면 호출된다.</summary>
    public event Action Defeat;

    private void Awake()
    {
        if (enemy == null)
        {
            Debug.LogWarning("[Battle] Enemy가 지정되지 않았습니다.", this);
        }

        if (player == null)
        {
            Debug.LogWarning("[Battle] Player가 지정되지 않았습니다.", this);
        }

        if (turnManager == null)
        {
            Debug.LogWarning("[Battle] TurnManager가 지정되지 않아 전투가 끝나도 턴 진행을 멈출 수 없습니다.", this);
        }
    }

    private void Start()
    {
        Subscribe(player);
        Subscribe(enemy);
    }

    private void OnDestroy()
    {
        Unsubscribe(player);
        Unsubscribe(enemy);
    }

    private void Subscribe(Character character)
    {
        if (character == null)
        {
            return;
        }
        character.Died += OnCharacterDied;
        character.DeathFinished += OnCharacterDeathFinished;
    }

    private void Unsubscribe(Character character)
    {
        if (character == null)
        {
            return;
        }
        character.Died -= OnCharacterDied;
        character.DeathFinished -= OnCharacterDeathFinished;
    }

    /// <summary>사망하는 순간: 승패를 기록하고 TurnManager를 꺼서 턴 진행을 멈춘다.</summary>
    private void OnCharacterDied(Character character)
    {
        if (IsBattleOver)
        {
            Debug.Log($"[Battle] 이미 전투가 끝나 '{character.name}'의 사망은 승패에 반영하지 않습니다.", this);
            return;
        }

        if (character == player)
        {
            result = BattleResult.PlayerDefeat;
            Debug.Log($"[Battle] 플레이어 '{character.name}'가 사망해 패배했습니다.", this);
        }
        else if (character == enemy)
        {
            result = BattleResult.PlayerWin;
            Debug.Log($"[Battle] 적 '{character.name}'가 사망해 승리했습니다.", this);
        }
        else
        {
            return;
        }

        if (turnManager != null)
        {
            turnManager.gameObject.SetActive(false);
            Debug.Log("[Battle] 전투가 끝나 TurnManager를 꺼서 턴 진행을 멈춥니다.", this);
        }
    }

    /// <summary>사망 애니메이션이 끝나면: 승패를 정한 캐릭터의 애니메이션일 때 Win 또는 Defeat를 알린다.</summary>
    private void OnCharacterDeathFinished(Character character)
    {
        if (resultAnnounced)
        {
            return;
        }

        if (result == BattleResult.PlayerWin && character == enemy)
        {
            resultAnnounced = true;
            Debug.Log("[Battle] 승리", this);
            Win?.Invoke();
        }
        else if (result == BattleResult.PlayerDefeat && character == player)
        {
            resultAnnounced = true;
            Debug.Log("[Battle] 패배", this);
            Defeat?.Invoke();
        }
    }
}
