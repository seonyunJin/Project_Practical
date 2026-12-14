using System;
using UnityEngine;

/// <summary>
/// 증강 하나의 정보. (나중에 데이터 테이블의 한 줄이 이 클래스 하나가 된다)
/// 인스펙터에는 공격력과 최대 체력 증가량만 보인다. id·이름·메커니즘 여부는 데이터 테이블을 붙일 때 채운다.
/// </summary>
[Serializable]
public class AugmentData
{
    [HideInInspector] public int id;

    [HideInInspector] public string displayName;

    /// <summary>메커니즘 증강이면 true, 능력치 증강이면 false</summary>
    [HideInInspector] public bool isMechanism;

    [Tooltip("능력치 증강: 공격력 증가량")]
    public int attackPower;

    [Tooltip("능력치 증강: 최대 체력 증가량")]
    public int maxHp;

    public AugmentData()
    {
    }

    public AugmentData(int attackPower, int maxHp)
    {
        this.attackPower = attackPower;
        this.maxHp = maxHp;
    }

    /// <summary>로그용 설명. 이름이 없으면 증가량으로 만든다. (예: "공격력 +1, 최대 체력 +10")</summary>
    public string Description
    {
        get
        {
            if (!string.IsNullOrEmpty(displayName))
            {
                return displayName;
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
}
