using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 전투 정보를 관리하고 승패를 판정한다. 씬의 관리용 오브젝트에 붙인다.
/// 1. 전투 상대(적)와 플레이어 정보를 가진다.
/// 2. 플레이어와 적의 사망 이벤트를 구독한다.
///    - 사망하는 순간(Died): 전투를 끝내고 TurnManager를 꺼서 턴 진행을 멈춘다. 플레이어가 죽으면 패배, 적이 죽으면 승리로 기록한다.
///    - 사망 애니메이션이 끝나면(DeathFinished): 기록한 결과에 따라 Win 또는 Defeat 이벤트로 알린다.
/// 3. 전투 시작(Start) 시 진행 데이터를 읽는다.
///    - 진행 데이터의 스테이지에 1을 더해 이번 스테이지(Stage)로 저장한다.
///    - 진행 데이터의 스테이지가 0이면(클리어한 전투 없음) 플레이어 캐릭터의 기본 능력치를 진행 데이터에 먼저 넣는다.
///    - 플레이어에 공격력, 최대 체력, 현재 체력을 넣는다.
///    - 증강 id를 전체 증강 목록에서 찾아, 메커니즘 증강만 플레이어의 증강 목록에 넣는다.
///    (Character.Awake가 체력을 인스펙터 최대 체력으로 채운 뒤, 여기서 진행 데이터 체력으로 덮어쓴다)
/// 4. 승리하면 Win을 알리기 전에 이번 스테이지와 플레이어의 현재 체력을 진행 데이터에 저장한다.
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

    /// <summary>이번 전투의 스테이지 (1부터)</summary>
    public int Stage { get; private set; } = 1;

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
        LoadProgress();
    }

    /// <summary>진행 데이터를 읽어 이번 스테이지를 정하고, 플레이어에 능력치와 메커니즘 증강을 넣는다.</summary>
    private void LoadProgress()
    {
        ProgressManager progress = ProgressManager.Instance;
        if (progress == null)
        {
            Debug.LogWarning("[Battle] 씬에 ProgressManager가 없어 진행 데이터를 읽지 못했습니다. 인스펙터 값으로 전투합니다.", this);
            return;
        }

        ProgressData data = progress.Data;
        Stage = data.stage + 1;

        if (player == null)
        {
            return;
        }

        // 아직 클리어한 전투가 없으면 플레이어 캐릭터의 기본 능력치를 진행 데이터에 먼저 넣는다.
        if (data.stage == 0)
        {
            progress.SetBaseStats(player);
        }

        List<MechanismAugment> mechanismAugments = new List<MechanismAugment>();
        foreach (OwnedAugment owned in data.augments)
        {
            // 능력치 증강은 효과가 이미 진행 데이터 수치에 들어 있으므로 목록에 넣지 않는다.
            if (progress.FindAugment(owned.id) is MechanismAugment mechanism)
            {
                mechanismAugments.Add(mechanism);
            }
        }

        player.ApplyProgress(data.attackPower, data.maxHp, data.currentHp, mechanismAugments);
        Debug.Log($"[Battle] 진행 데이터 읽기: 스테이지 {Stage}, 공격력 {player.AttackPower}, 체력 {player.CurrentHp}/{player.MaxHp}, " +
                  $"증강 {data.augments.Count}개 (메커니즘 {mechanismAugments.Count}개)", this);
    }

    /// <summary>승리 시: 이번 스테이지와 플레이어의 현재 체력을 진행 데이터에 저장한다.</summary>
    private void SaveProgress()
    {
        if (ProgressManager.Instance == null)
        {
            Debug.LogWarning("[Battle] 씬에 ProgressManager가 없어 전투 결과를 진행 데이터에 저장하지 못했습니다.", this);
            return;
        }

        ProgressManager.Instance.SaveBattleResult(Stage, player != null ? player.CurrentHp : 0);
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
            SaveProgress(); // 증강 선택(Win → EnhanceUI)보다 먼저 저장한다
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
