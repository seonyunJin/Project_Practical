using System;
using System.Collections.Generic;

/// <summary>플레이어 캐릭터 종류</summary>
public enum PlayerCharacterType
{
    Knight,
}

/// <summary>
/// 진행 데이터. 씬(스테이지)이 바뀌어도 이어지는 플레이어 정보를 담는다. (값만 담는 클래스)
/// 능력치 증강으로 바뀐 값과 선택한 메커니즘 증강을 여기에 저장한다.
/// </summary>
[Serializable]
public class ProgressData
{
    /// <summary>플레이어 캐릭터 종류</summary>
    public PlayerCharacterType characterType;

    /// <summary>스테이지 단계 (1부터 시작)</summary>
    public int stage = 1;

    /// <summary>플레이어의 공격력</summary>
    public int attackPower;

    /// <summary>플레이어의 최대 체력</summary>
    public int maxHp;

    /// <summary>플레이어의 현재 체력</summary>
    public int currentHp;

    /// <summary>선택한 메커니즘 증강 id 목록 (증강 정보가 구체화되면 바꾼다)</summary>
    public List<int> mechanismAugments = new List<int>();
}
