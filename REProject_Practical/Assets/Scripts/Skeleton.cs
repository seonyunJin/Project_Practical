using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 해골 몬스터. Monster를 상속해 체력·피해·사망 기능을 그대로 가진다.
/// 해골의 스킬(공격 최대 10개, 비공격 최대 10개)을 여기서 정의한다. 언제 어떤 스킬을 쓸지(행동)는 이후 설계한다.
/// </summary>
public class Skeleton : Monster
{
    [Header("스킬")]
    [Tooltip("공격 스킬 (최대 10개). 현재 적 턴에는 항상 첫 번째 공격 스킬을 쓴다")]
    [SerializeField] private List<Skill> attackSkills = new List<Skill>
    {
        new Skill("Attack01", AttackType.Slash),      // Animator 상태 Slash
        new Skill("Attack02", AttackType.HugeAttack), // Animator 상태 HugeAttack
    };

    public override IReadOnlyList<Skill> Skills => attackSkills;
}
