using UnityEngine;

/// <summary>
/// 전투 정보를 관리한다. 씬의 관리용 오브젝트에 붙인다.
/// 현재는 전투 상대(적)와 플레이어 정보만 가지고 있다.
/// </summary>
public class BattleManager : MonoBehaviour
{
    [Tooltip("이번 전투의 적")]
    [SerializeField] private Monster enemy;

    [Tooltip("이번 전투의 플레이어 (적의 공격은 항상 플레이어가 맞는다)")]
    [SerializeField] private Player player;

    public Monster Enemy => enemy;
    public Player Player => player;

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
    }
}
