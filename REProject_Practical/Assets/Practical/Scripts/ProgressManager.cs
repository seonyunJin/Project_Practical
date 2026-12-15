using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// 진행 데이터(ProgressData)를 들고 다닌다. 씬이 바뀌어도 사라지지 않는다. (싱글톤 + DontDestroyOnLoad)
/// 1. 캐릭터를 선택하면 SelectCharacter로 캐릭터 종류만 저장한다. (선택창이 생기기 전까지는 기본값 Knight)
///    기본 능력치는 스테이지가 0일 때 전투 시작 시 BattleManager가 SetBaseStats로 플레이어 캐릭터의 값을 넣는다.
///    씬이 다시 켜져 ProgressManager가 또 생기면, 새로 생긴 쪽을 지우므로 진행 데이터가 이어진다.
/// 2. 증강을 선택하면 AddAugment로 증강 id를 진행 데이터 증강 목록에 추가한다.
///    이미 가진 증강이면 스택(같은 증강을 선택한 횟수)을 올린다. 그 뒤 증강의 OnSelected로 효과를 반영한다.
/// 3. 승리하면 BattleManager가 SaveBattleResult로 이번 스테이지와 플레이어의 현재 체력을 저장한다.
/// 4. 전투 시작 시 BattleManager가 진행 데이터를 읽는다. 증강 id는 FindAugment로 전체 증강 목록에서 찾는다.
///
/// 씬 배치: 최상위(부모 없는) 빈 오브젝트에 붙인다. (DontDestroyOnLoad는 최상위 오브젝트에만 동작한다)
/// </summary>
public class ProgressManager : MonoBehaviour
{
    public static ProgressManager Instance { get; private set; }

    [Header("증강")]
    [Tooltip("게임의 모든 증강 목록 (AugmentDatabase 에셋). 진행 데이터의 증강 id로 증강을 찾는다")]
    [SerializeField] private AugmentDatabase augmentDatabase;

    [Header("진행 데이터 (확인용)")]
    [Tooltip("현재 진행 데이터. 플레이 중 저장된 값을 확인하는 용도다")]
    [SerializeField] private ProgressData data = new ProgressData();

    public ProgressData Data => data;

    /// <summary>게임의 모든 증강 목록 (증강 선택 후보를 뽑을 때 쓴다)</summary>
    public AugmentDatabase AugmentDatabase => augmentDatabase;

    /// <summary>진행 데이터에서 이 id 증강의 스택(선택한 횟수)을 알려 준다. 가지고 있지 않으면 0.</summary>
    public int GetStack(int id)
    {
        OwnedAugment owned = FindOwnedAugment(id);
        return owned != null ? owned.stack : 0;
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            // 이미 진행 데이터를 들고 있는 ProgressManager가 있다. (씬이 다시 켜진 경우)
            Destroy(gameObject);
            return;
        }

        Instance = this;
        DontDestroyOnLoad(gameObject);
    }

    private void OnDestroy()
    {
        if (Instance == this)
        {
            Instance = null;
        }
    }

    /// <summary>
    /// 캐릭터 선택창에서 호출한다. 진행 데이터를 새로 만들고 캐릭터 종류만 저장한다.
    /// 기본 능력치는 첫 전투 시작 시(스테이지 0) BattleManager가 SetBaseStats로 넣는다.
    /// </summary>
    public void SelectCharacter(PlayerCharacterType type)
    {
        data = new ProgressData
        {
            characterType = type,
            stage = 0, // 첫 전투 시작 시 BattleManager가 1을 더해 1스테이지가 된다
        };
        Debug.Log($"[Progress] 캐릭터 {type} 선택", this);
    }

    /// <summary>
    /// 스테이지가 0일 때(아직 클리어한 전투가 없을 때) 전투 시작 시 BattleManager가 호출한다.
    /// 플레이어 캐릭터의 기본 능력치(인스펙터 값)를 진행 데이터에 넣는다. 현재 체력은 최대 체력으로 둔다.
    /// </summary>
    public void SetBaseStats(Player player)
    {
        data.attackPower = player.AttackPower;
        data.maxHp = player.MaxHp;
        data.currentHp = player.MaxHp;
        Debug.Log($"[Progress] 기본 능력치 저장 ({data.characterType}): 공격력 {data.attackPower}, 최대 체력 {data.maxHp}", this);
    }

    /// <summary>
    /// 선택한 증강을 진행 데이터에 저장한다.
    /// - 처음 선택한 증강: 증강 목록에 {id, 스택 1}을 추가한다.
    /// - 이미 가진 증강: 스택이 최대 스택보다 작으면 1 올리고, 최대면 경고하고 무시한다.
    /// 추가하거나 스택을 올렸으면 증강의 OnSelected로 효과(능력치 증가 등)를 반영한다.
    /// </summary>
    public void AddAugment(Augment augment)
    {
        if (augment == null)
        {
            return;
        }

        OwnedAugment owned = FindOwnedAugment(augment.Id);
        if (owned == null)
        {
            owned = new OwnedAugment { id = augment.Id, stack = 1 };
            data.augments.Add(owned);
        }
        else if (owned.stack >= augment.MaxStack)
        {
            // 원칙적으로 최대 스택에 도달한 증강은 선택 후보에서 빠져야 한다.
            // 게임 중에 이 경고가 나오면 증강 후보 뽑기 쪽 문제다.
            Debug.LogWarning($"[Progress] 증강 '{augment.Description}'(id {augment.Id})는 이미 최대 스택({augment.MaxStack})이라 무시했습니다.", augment);
            return;
        }
        else
        {
            owned.stack++;
        }

        augment.OnSelected(data);
        Debug.Log($"[Progress] 증강 '{augment.Description}'(id {augment.Id}) 저장: 스택 {owned.stack}/{augment.MaxStack} " +
                  $"(공격력 {data.attackPower}, 체력 {data.currentHp}/{data.maxHp})", this);
    }

    /// <summary>
    /// 승리 시 BattleManager가 호출한다. 이번 스테이지와 플레이어의 현재 체력을 저장한다.
    /// (승리 → 이 저장 → 증강 선택 순서라, 최대 체력 증강을 고르면 저장된 체력에 증가량이 더해진다)
    /// </summary>
    public void SaveBattleResult(int stage, int currentHp)
    {
        data.stage = stage;
        data.currentHp = currentHp;
        Debug.Log($"[Progress] 전투 결과 저장: 스테이지 {stage} 클리어, 체력 {currentHp}/{data.maxHp}", this);
    }

    /// <summary>전체 증강 목록에서 id로 증강을 찾는다. 없으면 경고하고 null.</summary>
    public Augment FindAugment(int id)
    {
        if (augmentDatabase == null)
        {
            Debug.LogWarning("[Progress] 전체 증강 목록(AugmentDatabase)이 연결되지 않아 증강을 찾을 수 없습니다.", this);
            return null;
        }

        Augment augment = augmentDatabase.Find(id);
        if (augment == null)
        {
            Debug.LogWarning($"[Progress] 전체 증강 목록에 id {id} 증강이 없습니다.", augmentDatabase);
        }
        return augment;
    }

    /// <summary>
    /// 테스트용: 현재 씬을 다시 불러온다. (다음 스테이지로 넘어간 상황을 현재 씬만으로 확인한다)
    /// 플레이 중에 ProgressManager 인스펙터의 ⋮ 메뉴(또는 컴포넌트 이름 우클릭)에서 실행한다.
    /// </summary>
    [ContextMenu("테스트: 현재 씬 다시 불러오기")]
    private void ReloadCurrentScene()
    {
        if (!Application.isPlaying)
        {
            Debug.LogWarning("[Progress] 씬 다시 불러오기는 플레이 중에만 쓸 수 있습니다.", this);
            return;
        }

        Scene scene = SceneManager.GetActiveScene();
        Debug.Log($"[Progress] 테스트: 씬 '{scene.name}'을 다시 불러옵니다.", this);
        SceneManager.LoadScene(scene.buildIndex);
    }

    /// <summary>진행 데이터 증강 목록에서 id로 찾는다. 없으면 null.</summary>
    private OwnedAugment FindOwnedAugment(int id)
    {
        foreach (OwnedAugment owned in data.augments)
        {
            if (owned.id == id)
            {
                return owned;
            }
        }
        return null;
    }
}
