using System;
using UnityEngine;

/// <summary>
/// 공격 타입. 피격 애니메이션을 고를 때 쓴다. 차후에 추가되거나 바뀔 수 있다.
///
/// [경고] 각 값의 숫자는 Animator의 Int 파라미터 HitType 값과 연결되어 있다.
///  - 이미 있는 값의 숫자를 바꾸거나 순서를 바꾸지 말 것. (모든 캐릭터의 피격 애니메이션이 어긋난다)
///  - 새 타입은 맨 뒤에 다음 숫자로 추가할 것.
///  - 쓰지 않게 된 숫자는 다른 타입에 다시 쓰지 말 것.
///  - 값을 추가하면 각 캐릭터 Animator에 HitType 전환도 추가할 것.
/// </summary>
public enum AttackType
{
    Slash = 0,
    Pierce = 1,
    HugeAttack = 2,
}

/// <summary>
/// 스킬 하나의 설정. (트리거, 공격 여부, 공격 타입, 계수, 기본 피해량)
/// 캐릭터마다 공격 스킬 최대 10개, 비공격 스킬 최대 10개를 가지며, Knight·Skeleton 같은 하위 클래스에서 정의한다.
/// 비공격 스킬(방어 등)은 공격 타입·계수·기본 피해량을 쓰지 않고, 적에게 피해를 주지 않는다.
/// </summary>
[Serializable]
public class Skill
{
    [Tooltip("이 스킬의 Animator Trigger 이름 (버튼 On Click()에 적는 값)")]
    public string triggerName;

    [Tooltip("공격 스킬인지. 끄면 비공격 스킬(방어 등)로, 적에게 피해를 주지 않는다")]
    public bool isAttack = true;

    [Tooltip("공격 타입 (공격 스킬만 사용)")]
    public AttackType attackType;

    [Tooltip("공격력에 곱하는 값 (공격 스킬만 사용)")]
    [Min(0f)]
    public float coefficient = 1f;

    [Tooltip("공격력과 상관없이 더하는 피해량 (공격 스킬만 사용. 몬스터는 현재 이 값이 곧 피해량)")]
    [Min(0)]
    public int baseDamage = 0;

    /// <summary>인스펙터에서 목록에 새로 추가할 때 쓰인다. (기본값: 공격 스킬)</summary>
    public Skill()
    {
    }

    /// <summary>공격 스킬</summary>
    public Skill(string triggerName, AttackType attackType)
    {
        this.triggerName = triggerName;
        this.attackType = attackType;
    }

    /// <summary>비공격 스킬 (방어 등)</summary>
    public static Skill NonAttack(string triggerName)
    {
        return new Skill { triggerName = triggerName, isAttack = false };
    }
}
