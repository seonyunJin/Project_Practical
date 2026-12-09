using System;
using UnityEngine;

/// <summary>
/// 플레이어 캐릭터의 부모 클래스. (Knight 등)
/// 버튼 입력을 받아 TurnManager에 공격을 요청하고, 받아들여지면 적에게 피해를 준다.
/// 턴 확인, IDLE 확인, 애니메이션 실행, 턴 넘기기는 TurnManager가 한다.
/// 피해량 = 공격력 x 계수 + 기본 피해량
/// </summary>
public class Player : Character
{
    /// <summary>공격 하나의 설정. (트리거, 계수, 기본 피해량)</summary>
    [Serializable]
    public class Attack
    {
        [Tooltip("이 공격의 Animator Trigger 이름 (버튼 On Click()에 적는 값)")]
        public string triggerName;

        [Tooltip("공격력에 곱하는 값")]
        [Min(0f)]
        public float coefficient = 1f;

        [Tooltip("공격력과 상관없이 더하는 피해량")]
        [Min(0)]
        public int baseDamage = 0;

        public Attack(string triggerName)
        {
            this.triggerName = triggerName;
        }
    }

    [Header("공격")]
    [Tooltip("공격력")]
    [Min(0)]
    [SerializeField] private int attackPower = 10;

    [SerializeField] private Attack attack1 = new Attack("Attack01");
    [SerializeField] private Attack attack2 = new Attack("Attack02");
    [SerializeField] private Attack attack3 = new Attack("Attack03");

    [Header("연결")]
    [Tooltip("씬의 TurnManager")]
    [SerializeField] private TurnManager turnManager;

    [Tooltip("씬의 UIManager (입력 차단 확인용)")]
    [SerializeField] private UIManager uiManager;

    [Tooltip("씬의 BattleManager (적 정보를 받아 온다)")]
    [SerializeField] private BattleManager battleManager;

    /// <summary>BattleManager에서 받아 와 저장해 둔 적. 공격할 때마다 사용한다.</summary>
    private Monster enemy;

    public int AttackPower => attackPower;

    protected virtual void Start()
    {
        if (turnManager == null)
        {
            Debug.LogWarning($"[Player] '{name}'에 TurnManager가 연결되지 않았습니다. 공격할 수 없습니다.", this);
        }

        if (uiManager == null)
        {
            Debug.LogWarning($"[Player] '{name}'에 UIManager가 연결되지 않아 입력 차단(턴 알림 표시 중 등)을 확인할 수 없습니다.", this);
        }

        if (battleManager == null)
        {
            Debug.LogWarning($"[Player] '{name}'에 BattleManager가 연결되지 않아 적 정보를 받을 수 없습니다.", this);
        }
        else
        {
            enemy = battleManager.Enemy;
        }
    }

    /// <summary>
    /// 버튼에서 호출한다. (Button > On Click()에 이 함수를 연결하고 트리거 이름을 적는다)
    /// 예: Slash 버튼 → "Attack01"
    /// </summary>
    public void UseSkill(string triggerName)
    {
        if (IsDead)
        {
            Debug.Log($"[Player] '{name}'는 사망해서 공격할 수 없습니다.", this);
            return;
        }

        if (uiManager != null && uiManager.IsInputBlocked)
        {
            Debug.Log("[Player] 입력이 막혀 있는 상태(턴 알림 표시 중 등)라서 입력을 무시했습니다.", this);
            return;
        }

        if (turnManager == null)
        {
            Debug.LogWarning($"[Player] '{name}'에 TurnManager가 연결되지 않았습니다.", this);
            return;
        }

        Attack attack = FindAttack(triggerName);
        if (attack == null)
        {
            Debug.LogWarning($"[Player] '{name}'에 트리거 '{triggerName}'를 쓰는 공격이 없습니다.", this);
            return;
        }

        if (!turnManager.TryPlayerAction(Animator, triggerName))
        {
            return;
        }

        int damage = CalculateDamage(attack);
        Debug.Log($"[Player] '{name}'가 '{triggerName}' 공격 (피해량 {damage} = 공격력 {attackPower} x {attack.coefficient} + {attack.baseDamage})", this);

        if (enemy == null)
        {
            Debug.LogWarning($"[Player] 공격할 적이 없습니다. BattleManager의 Enemy를 확인하세요.", this);
            return;
        }

        enemy.TakeDamage(damage);
    }

    /// <summary>피해량 = 공격력 x 계수 + 기본 피해량 (반올림)</summary>
    public int CalculateDamage(Attack attack)
    {
        return Mathf.RoundToInt(attackPower * attack.coefficient) + attack.baseDamage;
    }

    private Attack FindAttack(string triggerName)
    {
        if (attack1.triggerName == triggerName) return attack1;
        if (attack2.triggerName == triggerName) return attack2;
        if (attack3.triggerName == triggerName) return attack3;
        return null;
    }
}
