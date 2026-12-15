using UnityEngine;

/// <summary>
/// 능력치 증강. 선택하면 증가값을 진행 데이터에 더한다.
/// 중첩 가능하며, 최대 스택 기본값은 10이다. (나중에 데이터 테이블로 증강마다 재정의한다)
/// 에셋 만들기: Project 창 우클릭 → Create → Augment → Status
/// </summary>
[CreateAssetMenu(fileName = "StatusAugment", menuName = "Augment/Status")]
public class StatusAugment : Augment
{
    [Tooltip("공격력 증가량")]
    [SerializeField] private int attackPower;

    [Tooltip("최대 체력 증가량 (현재 체력도 같은 양만큼 늘어난다)")]
    [SerializeField] private int maxHp;

    public int AttackPower => attackPower;
    public int MaxHp => maxHp;

    public StatusAugment()
    {
        // 능력치 증강의 최대 스택 기본값 (새 에셋을 만들 때 적용되고, 저장된 값이 있으면 그 값을 쓴다)
        maxStack = 10;
    }

    /// <summary>로그용 설명. 이름이 없으면 증가량으로 만든다. (예: "공격력 +1, 최대 체력 +10")</summary>
    public override string Description
    {
        get
        {
            if (!string.IsNullOrEmpty(DisplayName))
            {
                return DisplayName;
            }

            string text = "";
            if (attackPower != 0)
            {
                text += $"공격력 +{attackPower}";
            }
            if (maxHp != 0)
            {
                text += (text.Length > 0 ? ", " : "") + $"최대 체력 +{maxHp}";
            }
            return text.Length > 0 ? text : "효과 없음";
        }
    }

    /// <summary>공격력과 최대 체력 증가값을 진행 데이터에 더한다. 최대 체력이 늘면 현재 체력도 같은 양만큼 늘린다.</summary>
    public override void OnSelected(ProgressData data)
    {
        data.attackPower += attackPower;
        data.maxHp += maxHp;
        data.currentHp += maxHp;
    }
}
