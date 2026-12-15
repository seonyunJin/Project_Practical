using System;
using System.Collections.Generic;

/// <summary>플레이어 캐릭터 종류</summary>
public enum PlayerCharacterType
{
    Knight,
}

/// <summary>
/// 진행 데이터. 씬(스테이지)이 바뀌어도 이어지는 플레이어 정보를 담는다. (값만 담는 클래스)
/// 능력치 증강으로 바뀐 값과 선택한 증강(id, 스택)을 여기에 저장한다.
/// </summary>
[Serializable]
public class ProgressData
{
    /// <summary>플레이어 캐릭터 종류</summary>
    public PlayerCharacterType characterType;

    /// <summary>
    /// 마지막으로 클리어한 스테이지 (0이면 아직 없음).
    /// 전투 시작 시 BattleManager가 여기에 1을 더해 이번 스테이지로 쓰고, 승리하면 그 값을 다시 저장한다.
    /// </summary>
    public int stage = 0;

    /// <summary>플레이어의 공격력</summary>
    public int attackPower;

    /// <summary>플레이어의 최대 체력</summary>
    public int maxHp;

    /// <summary>플레이어의 현재 체력</summary>
    public int currentHp;

    /// <summary>선택한 증강 목록 (능력치·메커니즘 증강 모두)</summary>
    public List<OwnedAugment> augments = new List<OwnedAugment>();
}

/// <summary>진행 데이터에 저장하는 선택한 증강 하나. (증강 id + 같은 증강을 선택한 횟수)</summary>
[Serializable]
public class OwnedAugment
{
    /// <summary>증강 id (Augment.Id)</summary>
    public int id;

    /// <summary>같은 증강을 선택한 횟수 (1부터)</summary>
    public int stack;
}
