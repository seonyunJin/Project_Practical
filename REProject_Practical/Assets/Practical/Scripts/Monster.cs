using UnityEngine;

/// <summary>
/// 몬스터(적) 캐릭터의 부모 클래스. (Skeleton 등)
/// 적 턴에 TurnManager가 TakeTurn을 호출하면 스킬을 하나 골라 사용하고 대상(플레이어)에게 피해를 준다.
/// 현재: 항상 첫 번째 공격 스킬을 쓰고, 피해량은 그 스킬의 기본 피해량(인스펙터 입력)이다.
/// 몬스터별 전투 메커니즘(스킬 선택, 피해 계산)은 차후 설계한다.
/// </summary>
public class Monster : Character
{
    [Header("테스트")]
    [Tooltip("테스트용: 컴포넌트 메뉴(⋮) > '트리거 보내기 테스트'로 보낼 Trigger 이름")]
    [SerializeField] private string testTriggerName = "Attack01";

    /// <summary>
    /// 적 턴 행동. 스킬을 골라 애니메이션을 실행하고, 타격 프레임(HitTiming)에 대상에게 피해를 준다.
    /// 애니메이션이 끝나는 것은 Character가 TurnManager에 알린다.
    /// </summary>
    public void TakeTurn(Character target)
    {
        Skill skill = ChooseSkill();
        if (skill == null)
        {
            Debug.LogWarning($"[Monster] '{name}'에 사용할 스킬이 없습니다.", this);
            return;
        }

        int damage = skill.baseDamage;

        if (target == null)
        {
            Debug.LogWarning($"[Monster] '{name}'가 공격할 대상이 없습니다. BattleManager의 Player를 확인하세요.", this);
        }
        else
        {
            // 피해는 타격 프레임(Animation Event HitTiming)에 들어간다.
            WaitHitTiming(target, damage, skill.attackType);
        }

        if (PlaySkill(skill.triggerName))
        {
            Debug.Log($"[Monster] '{name}'가 '{skill.triggerName}' 공격 ({skill.attackType}, 피해량 {damage})", this);
        }
    }

    /// <summary>
    /// 사용할 스킬을 고른다. 현재는 항상 첫 번째 공격 스킬.
    /// (몬스터별 전투 메커니즘은 차후 설계)
    /// </summary>
    protected virtual Skill ChooseSkill()
    {
        foreach (Skill skill in Skills)
        {
            if (skill != null && skill.isAttack)
            {
                return skill;
            }
        }
        return null;
    }

    /// <summary>
    /// 테스트용: Animator에 트리거가 전달되는지 확인한다. 턴과 상관없이 바로 보낸다.
    /// 플레이 중 인스펙터에서 이 컴포넌트의 ⋮ 메뉴 > '트리거 보내기 테스트'를 누른다.
    /// </summary>
    [ContextMenu("트리거 보내기 테스트")]
    private void TestSendTrigger()
    {
        if (!Application.isPlaying)
        {
            Debug.Log("[Monster] 트리거 테스트는 플레이 중에만 할 수 있습니다.", this);
            return;
        }

        PlaySkill(testTriggerName);
    }
}
