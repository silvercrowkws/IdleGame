using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;

/// <summary>
/// 캐릭터(Canvas 의 Image) 한 개를 제어한다.
///
/// [1] Idle 랜덤 액션
///   Idle 이 한 바퀴 끝날 때마다 idleRepeatChance(50%) 로 Idle 반복,
///   나머지는 actionTriggers 중 하나를 균등 확률로 발사.
///
/// [2] 집어들기 (마우스 누름 → 드래그 → 놓기)
///   누름   : Grab(Trigger) 발사 + Grabbed = true  → Any State → Dangle
///   드래그 : 캐릭터가 마우스를 따라 움직임. Dangle 상태에서 빙글빙글 돌리거나 격하게 흔들면 Dizzy(Trigger) 발사
///   놓기   : Grabbed = false  → (Animator 가) Surprise → Idle
///           놓은 뒤 원래 자리로 부드럽게 돌아간다 (returnHomeOnRelease)
///
/// Animator 설정
///  - 파라미터 : EyeBlink, LookAround, Stomp (Trigger) / Grab, Dizzy (Trigger) / Grabbed (Bool)
///  - Idle 상태 Tag = "Idle",  Dangle 상태 Tag = "Dangle"
///  - Idle → 각 액션 : Condition = 해당 Trigger, Has Exit Time OFF, Duration 0
///  - 각 액션 → Idle : Has Exit Time ON (1), Duration 0
///  - Any State → Dangle : Grab, Has Exit Time OFF, Can Transition To Self OFF
///  - Dangle → Dizzy / Dangle → Surprise / Dizzy → Surprise / Dizzy → Dangle / Surprise → Idle 는 지난번 표대로
///
/// 필수 조건: Image 의 Raycast Target ON, 씬에 EventSystem + Canvas 의 Graphic Raycaster.
/// </summary>
[RequireComponent(typeof(Animator))]
public class CharacterIdleController : MonoBehaviour,
    IPointerDownHandler, IPointerUpHandler, IBeginDragHandler, IDragHandler
{
    [Header("Animator")]
    [Tooltip("Idle 상태에 지정한 Animator Tag")]
    [SerializeField] private string idleTag = "Idle";
    [Tooltip("Dangle 상태에 지정한 Animator Tag")]
    [SerializeField] private string dangleTag = "Dangle";
    [SerializeField] private int layer = 0;

    [Header("확률")]
    [Range(0f, 1f)][SerializeField] private float idleRepeatChance = 0.5f;

    [Header("Idle 이후 실행할 액션 Trigger (균등 확률)")]
    [Tooltip("Surprise / Dizzy / Grab 은 넣지 말 것 (집어들기 흐름에서만 쓰임)")]
    [SerializeField]
    private string[] actionTriggers =
    {
        "EyeBlink", "LookAround", "Stomp"
    };

    [Header("집어들기 파라미터 이름")]
    [SerializeField] private string grabTrigger = "Grab";
    [SerializeField] private string grabbedBool = "Grabbed";
    [SerializeField] private string dizzyTrigger = "Dizzy";

    [Header("어지러움 판정 (빙글빙글 + 격한 좌우 흔들기)")]
    [Tooltip("최근 spinWindow 초 동안 쌓인 '방향 꺾임 각도 합'이 이 값(도)을 넘으면 Dizzy. 원 한 바퀴 = 360, 방향 반전 1번 = 180")]
    [SerializeField] private float spinAngleThreshold = 1260f;
    [Tooltip("각도를 합산하는 최근 시간 창(초)")]
    [SerializeField] private float spinWindow = 1.5f;
    [Tooltip("이 픽셀 이상 움직여야 방향을 한 번 샘플링 (손떨림 방지). 흔들기 폭이 이보다 커야 인정됨")]
    [SerializeField] private float minSampleDistance = 25f;

    [Header("놓은 뒤")]
    [Tooltip("OFF : 놓은 자리에 그대로 둔다 (게임을 끌 때까지 유지, 다시 켜면 처음 위치)")]
    [SerializeField] private bool returnHomeOnRelease = false;
    [SerializeField] private float returnSmoothTime = 0.15f;

    [Header("이동 범위 (부모 RectTransform 안으로 제한)")]
    [SerializeField] private bool clampToParent = true;
    [Tooltip("왼쪽, 아래, 오른쪽, 위 여백. 양수 = 안쪽으로 줄임 / 음수 = 이미지의 투명한 여백이 영역 밖으로 나가는 것을 허용")]
    [SerializeField] private Vector4 areaInset = Vector4.zero;

    private Animator animator;
    private RectTransform rect;
    private RectTransform parentRect;
    private Vector2 grabOffset;

    private readonly List<int> actionHashes = new List<int>();
    private int grabHash, grabbedHash, dizzyHash;
    private bool grabReady;

    // Idle 판정
    private int judgedLoop = 0;
    private bool wasInIdle = false;

    // 집어들기 상태
    private bool grabbed = false;
    private Vector2 homePos;
    private bool returning = false;
    private Vector2 returnVel;

    // 스핀 판정
    private Vector2 lastSamplePos;
    private Vector2 lastDir;
    private bool hasDir;
    private readonly Queue<float> sampleTimes = new Queue<float>();
    private readonly Queue<float> sampleAngles = new Queue<float>();
    private float spinSum;

    private void Awake()
    {
        animator = GetComponent<Animator>();
        rect = (RectTransform)transform;
        parentRect = rect.parent as RectTransform;

        BuildActionList();
        BuildGrabParams();
    }

    private void Start()
    {
        homePos = rect.localPosition;
    }

    private void OnEnable()
    {
        wasInIdle = false;
        judgedLoop = 0;
        grabbed = false;
        returning = false;
    }

    // ───────────────────────── 초기화 ─────────────────────────

    // Animator 에 실제로 존재하는 Trigger 만 후보로 등록
    private void BuildActionList()
    {
        actionHashes.Clear();
        foreach (string name in actionTriggers)
        {
            if (string.IsNullOrEmpty(name)) continue;
            int hash = Animator.StringToHash(name);
            if (HasParam(hash, AnimatorControllerParameterType.Trigger)) actionHashes.Add(hash);
            else Debug.LogWarning($"[{nameof(CharacterIdleController)}] '{name}' Trigger 가 Animator 에 없어 제외합니다.", this);
        }
    }

    private void BuildGrabParams()
    {
        grabHash = Animator.StringToHash(grabTrigger);
        grabbedHash = Animator.StringToHash(grabbedBool);
        dizzyHash = Animator.StringToHash(dizzyTrigger);

        grabReady =
            HasParam(grabHash, AnimatorControllerParameterType.Trigger) &&
            HasParam(grabbedHash, AnimatorControllerParameterType.Bool) &&
            HasParam(dizzyHash, AnimatorControllerParameterType.Trigger);

        if (!grabReady)
            Debug.LogWarning($"[{nameof(CharacterIdleController)}] Grab/Grabbed/Dizzy 파라미터가 Animator 에 없어 집어들기를 끕니다.", this);
    }

    private bool HasParam(int hash, AnimatorControllerParameterType type)
    {
        foreach (var p in animator.parameters)
            if (p.nameHash == hash && p.type == type) return true;
        return false;
    }

    // ───────────────────────── Update ─────────────────────────

    private void Update()
    {
        UpdateReturnHome();

        bool inTransition = animator.IsInTransition(layer);
        AnimatorStateInfo info = animator.GetCurrentAnimatorStateInfo(layer);

        // Dangle 이 아닐 때 남아있는 Dizzy 트리거는 지워서 쌓이지 않게 한다
        if (grabReady && !inTransition && !info.IsTag(dangleTag))
            animator.ResetTrigger(dizzyHash);

        // 잡고 있는 동안, 혹은 전환 중에는 Idle 판정을 하지 않는다
        if (grabbed || inTransition) return;

        bool inIdle = info.IsTag(idleTag);
        if (!inIdle)
        {
            wasInIdle = false;
            return;
        }

        // Idle 에 새로 진입 → 카운터 초기화
        if (!wasInIdle)
        {
            wasInIdle = true;
            judgedLoop = 0;
        }

        // normalizedTime 의 정수부 = 지금까지 끝낸 바퀴 수 (Loop Time ON 일 때 계속 증가)
        int finishedLoops = Mathf.FloorToInt(info.normalizedTime);
        if (finishedLoops <= judgedLoop) return;

        judgedLoop = finishedLoops;
        DecideNext();
    }

    private void DecideNext()
    {
        if (actionHashes.Count == 0) return;

        // 50% : Idle 한 번 더
        if (Random.value < idleRepeatChance) return;

        // 나머지 50% : 액션 중 하나를 균등 확률로 선택
        int pick = actionHashes[Random.Range(0, actionHashes.Count)];

        foreach (int h in actionHashes) animator.ResetTrigger(h);
        animator.SetTrigger(pick);
    }

    // ───────────────────────── 집어들기 ─────────────────────────

    public void OnPointerDown(PointerEventData e)
    {
        if (!grabReady || grabbed || e.button != PointerEventData.InputButton.Left) return;

        grabbed = true;
        returning = false;

        // 잡은 지점과 캐릭터 위치의 차이를 기억 (끌 때 캐릭터가 튀지 않게)
        if (TryGetPointerLocal(e, out Vector2 local))
            grabOffset = (Vector2)rect.localPosition - local;
        else
            grabOffset = Vector2.zero;

        // 대기 중이던 랜덤 액션 / 이전 Dizzy 를 모두 취소
        foreach (int h in actionHashes) animator.ResetTrigger(h);
        animator.ResetTrigger(dizzyHash);

        animator.SetBool(grabbedHash, true);
        animator.SetTrigger(grabHash);

        ResetSpin(e.position);
    }

    public void OnPointerUp(PointerEventData e)
    {
        if (!grabReady || !grabbed || e.button != PointerEventData.InputButton.Left) return;

        grabbed = false;
        animator.SetBool(grabbedHash, false);
        animator.ResetTrigger(grabHash);   // 아직 소비되지 않은 Grab 이 남아 있으면 제거

        if (returnHomeOnRelease)
        {
            returning = true;
            returnVel = Vector2.zero;
        }
    }

    public void OnBeginDrag(PointerEventData e)
    {
        ResetSpin(e.position);
    }

    public void OnDrag(PointerEventData e)
    {
        if (!grabbed) return;

        // 마우스 절대 위치를 따라간다 (범위 밖으로 나갔다 돌아와도 어긋나지 않음)
        if (TryGetPointerLocal(e, out Vector2 local))
        {
            Vector2 target = local + grabOffset;
            rect.localPosition = new Vector3(target.x, target.y, rect.localPosition.z);
            ClampToParent();
        }

        TrackSpin(e.position);
    }

    private void UpdateReturnHome()
    {
        if (!returning || grabbed) return;

        Vector2 cur = rect.localPosition;
        cur = Vector2.SmoothDamp(cur, homePos, ref returnVel, returnSmoothTime);
        if ((cur - homePos).sqrMagnitude < 0.01f)
        {
            cur = homePos;
            returning = false;
        }
        rect.localPosition = new Vector3(cur.x, cur.y, rect.localPosition.z);
    }

    private bool TryGetPointerLocal(PointerEventData e, out Vector2 local)
    {
        local = default;
        if (parentRect == null) return false;
        return RectTransformUtility.ScreenPointToLocalPointInRectangle(
            parentRect, e.position, e.pressEventCamera, out local);
    }

    // 캐릭터 Image 영역이 부모 RectTransform(SDCharacter) 밖으로 나가지 않게 밀어 넣는다
    private void ClampToParent()
    {
        if (!clampToParent || parentRect == null) return;

        Rect area = parentRect.rect;
        float minX = area.xMin + areaInset.x;
        float minY = area.yMin + areaInset.y;
        float maxX = area.xMax - areaInset.z;
        float maxY = area.yMax - areaInset.w;

        Bounds b = RectTransformUtility.CalculateRelativeRectTransformBounds(parentRect, rect);

        float dx = 0f, dy = 0f;

        if (b.size.x > maxX - minX) dx = (minX + maxX) * 0.5f - b.center.x;   // 영역보다 크면 가운데 정렬
        else if (b.min.x < minX) dx = minX - b.min.x;
        else if (b.max.x > maxX) dx = maxX - b.max.x;

        if (b.size.y > maxY - minY) dy = (minY + maxY) * 0.5f - b.center.y;
        else if (b.min.y < minY) dy = minY - b.min.y;
        else if (b.max.y > maxY) dy = maxY - b.max.y;

        if (dx != 0f || dy != 0f)
            rect.localPosition += new Vector3(dx, dy, 0f);
    }

    // ───────────────────────── 어지러움 판정 ─────────────────────────
    // 마우스 이동 방향이 꺾인 각도의 "절댓값"을 최근 spinWindow 초 동안 합산한다.
    //  - 원을 그리면 : 계속 같은 방향으로 꺾여서 쌓임
    //  - 좌우로 격하게 흔들면 : 반전할 때마다 180도씩 쌓임
    //  - 직선으로 끌고 다니면 : 거의 안 쌓임
    // 천천히 움직이면 오래된 값이 창 밖으로 빠져서 임계값에 못 닿는다.

    private bool IsInDangle()
    {
        return !animator.IsInTransition(layer) &&
               animator.GetCurrentAnimatorStateInfo(layer).IsTag(dangleTag);
    }

    private void ResetSpin(Vector2 pos)
    {
        lastSamplePos = pos;
        hasDir = false;
        spinSum = 0f;
        sampleTimes.Clear();
        sampleAngles.Clear();
    }

    private void TrackSpin(Vector2 pos)
    {
        // Dangle 이 아닐 때(Dizzy 중, 전환 중 등)는 판정하지 않고 계속 초기화
        if (!IsInDangle())
        {
            ResetSpin(pos);
            return;
        }

        Vector2 seg = pos - lastSamplePos;
        if (seg.magnitude < minSampleDistance) return;

        Vector2 dir = seg.normalized;
        float now = Time.unscaledTime;

        if (hasDir)
        {
            float a = Mathf.Abs(Vector2.SignedAngle(lastDir, dir));
            sampleTimes.Enqueue(now);
            sampleAngles.Enqueue(a);
            spinSum += a;
        }

        // 시간 창 밖으로 나간 샘플 제거
        while (sampleTimes.Count > 0 && now - sampleTimes.Peek() > spinWindow)
        {
            sampleTimes.Dequeue();
            spinSum -= sampleAngles.Dequeue();
        }

        lastDir = dir;
        hasDir = true;
        lastSamplePos = pos;

        if (spinSum >= spinAngleThreshold)
        {
            animator.SetTrigger(dizzyHash);
            ResetSpin(pos);
        }
    }
}