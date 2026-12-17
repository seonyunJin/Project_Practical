using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 증강 선택을 처리한다. 씬의 관리용 오브젝트에 붙인다.
/// 1. 승리하면 UIManager가 PrepareChoices를 호출한다. 전체 증강 목록(ProgressManager의 AugmentDatabase)에서
///    이미 최대 스택인 증강과 가중치가 0인 증강을 뺀 후보 중, 겹치지 않게 버튼 수만큼 뽑아 버튼에 하나씩 배정한다.
///    뽑을 때마다 가중치(Augment.Weight)에 비례한 확률로 하나를 고르고, 고른 증강은 후보에서 뺀다.
///    가진 증강 종류가 최대 종류 수(maxAugmentKinds) 이상이면, 가지고 있지 않은 증강은 후보에서 뺀다.
/// 2. 배정한 증강의 이름을 버튼 자식의 TextMeshPro 텍스트에 표시한다. 증강이 배정되지 않은 버튼은 숨긴다.
///    배정한 증강 수를 돌려준다. (0이면 UIManager가 증강 선택 화면을 건너뛴다)
/// 3. 버튼을 누르면 그 버튼에 배정된 증강을 선택한다. (버튼 클릭 연결은 코드가 한다. On Click 설정 불필요)
/// 4. 한 번의 배정에서 한 번만 선택할 수 있다. 선택한 증강을 ProgressManager로 진행 데이터에 저장하고,
///    AugmentSelected 이벤트로 알린다. (이후 UI 처리는 UIManager가 한다)
/// </summary>
public class AugmentManager : MonoBehaviour
{
    [Tooltip("증강 선택 버튼 (EnhanceUI의 버튼들). 버튼마다 증강 하나가 랜덤하게 배정되고, " +
             "버튼 자식의 TextMeshPro 텍스트에 증강 이름이 표시된다")]
    [SerializeField] private List<Button> choiceButtons = new List<Button>();

    [Tooltip("가질 수 있는 서로 다른 증강의 최대 종류 수. 이만큼 가지면 새 종류의 증강은 후보에 나오지 않고, " +
             "가진 증강 중 최대 스택이 아닌 것만 후보로 나온다")]
    [Min(1)]
    [SerializeField] private int maxAugmentKinds = 10;

    /// <summary>버튼 번호별로 배정된 증강 (버튼 번호 = 목록 번호)</summary>
    private readonly List<Augment> choices = new List<Augment>();

    /// <summary>이번 배정에서 이미 증강을 선택했는지</summary>
    private bool selected;

    /// <summary>버튼 번호별로 배정된 증강</summary>
    public IReadOnlyList<Augment> Choices => choices;

    /// <summary>증강을 선택하면 호출된다. (선택한 증강을 보낸다)</summary>
    public event Action<Augment> AugmentSelected;

    private void Awake()
    {
        // 버튼마다 자기 번호로 SelectAugment를 호출하도록 연결한다.
        for (int i = 0; i < choiceButtons.Count; i++)
        {
            if (choiceButtons[i] == null)
            {
                Debug.LogWarning($"[Augment] 선택 버튼 {i}번 칸이 비어 있습니다.", this);
                continue;
            }

            int index = i;
            choiceButtons[i].onClick.AddListener(() => SelectAugment(index));
        }
    }

    /// <summary>
    /// 후보 중에서 겹치지 않게 버튼 수만큼 가중치 비례로 뽑아 버튼에 배정하고, 버튼 텍스트에 증강 이름을 표시한다.
    /// 후보가 버튼 수보다 적으면 후보 수만큼만 배정하고, 남는 버튼은 숨긴다.
    /// 돌려주는 값: 배정한 증강 수
    /// </summary>
    public int PrepareChoices()
    {
        selected = false;
        choices.Clear();

        List<Augment> candidates = GetCandidates();
        int candidateCount = candidates.Count;

        // 남은 후보의 가중치 합 안에서 랜덤한 값을 골라 해당 증강을 뽑고, 뽑은 증강은 후보에서 뺀다.
        while (candidates.Count > 0 && choices.Count < choiceButtons.Count)
        {
            int pick = PickWeightedIndex(candidates);
            choices.Add(candidates[pick]);
            candidates.RemoveAt(pick);
        }

        // 배정된 버튼은 켜고 증강 이름을 표시한다. 배정되지 않은 버튼은 숨긴다.
        for (int i = 0; i < choiceButtons.Count; i++)
        {
            if (choiceButtons[i] == null)
            {
                continue;
            }

            bool assigned = i < choices.Count;
            choiceButtons[i].gameObject.SetActive(assigned);
            if (assigned)
            {
                ShowOnButton(i, choices[i]);
            }
        }

        Debug.Log($"[Augment] 증강 {choices.Count}개 배정 (후보 {candidateCount}개): " +
                  string.Join(", ", choices.ConvertAll(augment => $"{augment.Description}(가중치 {augment.Weight})")), this);

        int hidden = choiceButtons.Count - choices.Count;
        if (hidden > 0)
        {
            Debug.Log($"[Augment] 후보가 버튼 수({choiceButtons.Count}개)보다 적어 버튼 {hidden}개를 숨깁니다.", this);
        }
        return choices.Count;
    }

    /// <summary>가중치에 비례한 확률로 후보 하나의 번호를 고른다. (후보는 모두 가중치가 0보다 크다)</summary>
    private static int PickWeightedIndex(List<Augment> candidates)
    {
        float total = 0f;
        foreach (Augment augment in candidates)
        {
            total += augment.Weight;
        }

        float roll = UnityEngine.Random.Range(0f, total);
        for (int i = 0; i < candidates.Count; i++)
        {
            roll -= candidates[i].Weight;
            if (roll < 0f)
            {
                return i;
            }
        }
        // 부동소수점 오차로 끝까지 온 경우 마지막 후보
        return candidates.Count - 1;
    }

    /// <summary>
    /// 전체 증강 목록에서 이미 최대 스택인 증강과 가중치가 0인 증강을 뺀 후보 목록.
    /// 가진 증강 종류가 최대 종류 수 이상이면 가지고 있지 않은 증강(스택 0)도 뺀다.
    /// </summary>
    private List<Augment> GetCandidates()
    {
        List<Augment> candidates = new List<Augment>();

        ProgressManager progress = ProgressManager.Instance;
        if (progress == null)
        {
            Debug.LogWarning("[Augment] 씬에 ProgressManager가 없어 증강 후보를 만들 수 없습니다.", this);
            return candidates;
        }

        if (progress.AugmentDatabase == null)
        {
            Debug.LogWarning("[Augment] ProgressManager에 전체 증강 목록(AugmentDatabase)이 연결되지 않아 증강 후보를 만들 수 없습니다.", progress);
            return candidates;
        }

        int ownedKinds = progress.Data.augments.Count;
        bool kindsFull = ownedKinds >= maxAugmentKinds;
        if (kindsFull)
        {
            Debug.Log($"[Augment] 가진 증강 종류({ownedKinds}개)가 최대 종류 수({maxAugmentKinds}개)에 도달해 새 종류의 증강은 후보에서 뺍니다.", this);
        }

        foreach (Augment augment in progress.AugmentDatabase.Augments)
        {
            if (augment == null || augment.Weight <= 0f || candidates.Contains(augment))
            {
                continue;
            }

            int stack = progress.GetStack(augment.Id);
            if (stack >= augment.MaxStack)
            {
                continue;
            }

            // 종류가 가득 찼으면 이미 가진 증강만 후보로 남긴다.
            if (kindsFull && stack == 0)
            {
                continue;
            }

            candidates.Add(augment);
        }
        return candidates;
    }

    /// <summary>버튼 자식의 TextMeshPro 텍스트에 증강 이름을 표시한다.</summary>
    private void ShowOnButton(int index, Augment augment)
    {
        Button button = choiceButtons[index];
        if (button == null)
        {
            return;
        }

        TMP_Text text = button.GetComponentInChildren<TMP_Text>(true);
        if (text == null)
        {
            Debug.LogWarning($"[Augment] 선택 버튼 '{button.name}'에 TextMeshPro 텍스트가 없어 증강 이름을 표시하지 못했습니다.", button);
            return;
        }

        text.text = augment.Description;
    }

    /// <summary>
    /// 버튼을 누르면 호출된다. index 번호 버튼에 배정된 증강을 선택한다.
    /// 배정된 증강이 없거나 이미 선택했으면 무시한다.
    /// </summary>
    public void SelectAugment(int index)
    {
        if (selected)
        {
            Debug.Log("[Augment] 이미 증강을 선택해서 입력을 무시했습니다.", this);
            return;
        }

        if (index < 0 || index >= choices.Count)
        {
            Debug.LogWarning($"[Augment] {index}번 버튼에 배정된 증강이 없습니다. (배정 {choices.Count}개)", this);
            return;
        }

        selected = true;
        Augment augment = choices[index];
        Debug.Log($"[Augment] {index}번 증강 선택: {augment.Description} (id {augment.Id})", this);

        if (ProgressManager.Instance == null)
        {
            Debug.LogWarning("[Augment] 씬에 ProgressManager가 없어 선택한 증강을 진행 데이터에 저장하지 못했습니다.", this);
        }
        else
        {
            ProgressManager.Instance.AddAugment(augment);
        }

        AugmentSelected?.Invoke(augment);
    }
}
