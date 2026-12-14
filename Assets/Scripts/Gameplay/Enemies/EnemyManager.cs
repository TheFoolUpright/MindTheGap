using UnityEngine;
using UnityEngine.AI;

[RequireComponent(typeof(NavMeshAgent), typeof(EnemyPatrol))]
public class EnemyManager : MonoBehaviour
{
    public enum State { SpawnHold, Patrol, Detection, Chase, Lured, ChasePause, SearchLastSeen }

    [SerializeField] private State currentState;
    public State CurrentState => currentState;

    [Header("Detection")]
    [SerializeField, Min(0.1f)] private float sightRange = 8f;
    [SerializeField, Min(0f)] private float eyeHeight = 1f;
    [SerializeField, Min(0f)] private float reactionTime = 2.5f;
    [SerializeField] private LayerMask sightBlockers = Physics.DefaultRaycastLayers;

    [Header("Chase")]
    [SerializeField, Min(0.1f)] private float chaseSpeed = 4f;
    [SerializeField, Min(0.02f)] private float repathInterval = 0.2f;
    [Tooltip("Horizontal contact distance between the enemy and the Explorer body axes.")]
    [SerializeField, Min(0.05f)] private float catchDistance = 0.9f;

    [Header("Overload")]
    [SerializeField, Min(0f)] private float overloadRadius = 8f;
    [SerializeField, Min(0.1f)] private float lureArrivalRadius = 1.5f;
    [SerializeField, Min(0f)] private float lureWaitSeconds = 5f;
    [SerializeField, Min(0f)] private float chasePauseSeconds = 2f;

    [Header("Movement Audio")]
    [SerializeField] private AudioSource movementAudio;
    [SerializeField] private AudioClip staticFill;
    [SerializeField, Range(0f, 1f)] private float staticFillChance = 0.6f;

    private AudioClip regularStatic;
    private float normalStaticPitch;
    private float normalStaticVolume;

    private readonly LuredState lured = new LuredState();
    private readonly ChasePauseState chasePause = new ChasePauseState();
    private readonly SearchLastSeenState searching = new SearchLastSeenState();
    private Vector3 lastSeenPosition;
    private Vector3 travelDestination;
    private Vector3 progressPosition;
    private float progressDeadline;

    private readonly RaycastHit[] hits = new RaycastHit[32];
    private readonly SpawnHoldState spawnHold = new SpawnHoldState();
    private readonly PatrolState patrolling = new PatrolState();
    private readonly DetectionState detecting = new DetectionState();
    private readonly ChaseState chasing = new ChaseState();
    private BehaviourState active;
    private Animator enemyAnimator;
    private NavMeshAgent agent;
    private EnemyPatrol patrol;
    private ExplorerCaptureTarget explorer;
    private NavMeshPath chasePath;
    private NavMeshQueryFilter filter;
    private float patrolSpeed;

    private void Awake()
    {
        enemyAnimator = GetComponentInChildren<Animator>(true);
        agent = GetComponent<NavMeshAgent>();
        patrol = GetComponent<EnemyPatrol>();
        patrolSpeed = agent.speed;
        chasePath = new NavMeshPath();
        if (movementAudio != null)
        {
            regularStatic = movementAudio.clip;
            normalStaticPitch = movementAudio.pitch;
            normalStaticVolume = movementAudio.volume;
            movementAudio.loop = false;
        }
    }

    public void Initialize(MazeLayoutData layout, Transform layoutRoot)
    {
        Initialize(layout, layoutRoot, null);
    }

    public void Initialize(MazeLayoutData layout, Transform layoutRoot, ExplorerCaptureTarget target)
    {
        explorer = target;
        filter = new NavMeshQueryFilter { agentTypeID = agent.agentTypeID, areaMask = agent.areaMask };
        patrol.Initialize(agent, layout, layoutRoot);
        Enter(spawnHold);
    }

    private void Update()
    {
        if (active != null && agent.isActiveAndEnabled && agent.isOnNavMesh)
            active.Tick(this);
    }

    private void LateUpdate()
    {
        if (movementAudio == null || !movementAudio.isActiveAndEnabled)
            return;

        if (active == null || currentState == State.SpawnHold || currentState == State.Detection)
        {
            if (movementAudio.isPlaying)
                movementAudio.Stop();
            return;
        }

        movementAudio.pitch = currentState == State.Chase ? 2f * normalStaticPitch : normalStaticPitch;
        if (movementAudio.isPlaying)
            return;

        AudioClip nextClip = GameAudioManager.ResolveSfx("EnemyStatic", regularStatic, out float gain);
        AudioClip fill = GameAudioManager.ResolveSfx("EnemyStaticFill", staticFill, out float fillGain);
        if (fill != null && (nextClip == null || Random.value < staticFillChance))
        {
            nextClip = fill;
            gain = fillGain;
        }

        if (nextClip != null)
        {
            movementAudio.volume = normalStaticVolume * gain;
            movementAudio.clip = nextClip;
            movementAudio.Play();
        }
    }

    private void OnDisable()
    {
        if (movementAudio != null)
            movementAudio.Stop();
    }

    private void Enter(BehaviourState next)
    {
        active = next;
        currentState = next.Id;
        if (enemyAnimator != null)
            enemyAnimator.SetBool("IsChasing", currentState == State.Chase);

        next.Enter(this);
    }

    private void StopMoving()
    {
        agent.ResetPath();
        agent.isStopped = true;
    }

    private bool SeesExplorer()
    {
        if (explorer == null || !explorer.CanBeCaught)
            return false;

        Vector3 eye = transform.position + Vector3.up * eyeHeight;
        Vector3 offset = explorer.HeadPosition - eye;
        float distance = offset.magnitude;
        if (distance > sightRange)
            return false;

        if (distance < 0.001f)
            return true;

        int count = Physics.RaycastNonAlloc(eye, offset / distance, hits, distance,
            sightBlockers, QueryTriggerInteraction.Ignore);
        // A full buffer can omit the wall. Treat it as blocked.
        if (count == hits.Length)
            return false;

        for (int i = 0; i < count; i++)
        {
            Transform hit = hits[i].collider.transform;
            if (!hit.IsChildOf(transform) && !explorer.IsRigPart(hit))
                return false;
        }

        return true;
    }

    private bool TouchesExplorer()
    {
        Vector3 feet = explorer.FootPosition;
        Vector3 offset = transform.position - feet;
        float enemyBottom = transform.position.y - agent.baseOffset;
        return enemyBottom <= explorer.HeadPosition.y && enemyBottom + agent.height >= feet.y && offset.x * offset.x + offset.z * offset.z <= catchDistance * catchDistance;
    }

    public void ReactToOverload(Vector3 lampFloor)
    {
        if (active == null || !isActiveAndEnabled || !agent.isActiveAndEnabled || !agent.isOnNavMesh)
            return;

        Vector3 offset = transform.position - lampFloor;
        offset.y = 0f;
        if (offset.sqrMagnitude > overloadRadius * overloadRadius)
            return;

        // Chasers hear the overload even across a sealed door.
        if (active == chasing)
        {
            Enter(chasePause);
            return;
        }

        if (active == lured || active == chasePause || active == searching)
            return;

        if (TryStartTravel(lampFloor))
            Enter(lured);
    }

    private bool TryFollowPoint(Vector3 point, out Vector3 destination)
    {
        destination = point;
        if (!NavMesh.SamplePosition(point, out NavMeshHit hit, agent.radius + 0.2f, filter))
            return false;

        destination = hit.position;
        return agent.CalculatePath(destination, chasePath) &&
               chasePath.status == NavMeshPathStatus.PathComplete && agent.SetPath(chasePath);
    }

    private bool TryStartTravel(Vector3 point)
    {
        if (!TryFollowPoint(point, out travelDestination))
            return false;

        ResetProgressCheck();
        return true;
    }

    private void ResetProgressCheck()
    {
        progressPosition = agent.nextPosition;
        progressDeadline = Time.time + 4f;
    }

    private enum TravelStatus { Moving, Arrived, Blocked }

    private TravelStatus CheckTravel(float arrivalRadius)
    {
        Vector3 offset = travelDestination - agent.nextPosition;
        if (offset.sqrMagnitude <= arrivalRadius * arrivalRadius &&
            !agent.Raycast(travelDestination, out _))
            return TravelStatus.Arrived;

        if (agent.isPathStale || !agent.hasPath || agent.pathStatus != NavMeshPathStatus.PathComplete)
        {
            // A closing door may still leave a complete alternative route.
            if (!agent.CalculatePath(travelDestination, chasePath) ||
                chasePath.status != NavMeshPathStatus.PathComplete || !agent.SetPath(chasePath))
                return TravelStatus.Blocked;
        }

        // Local avoidance can stop a queued agent even with a valid path.
        if ((agent.nextPosition - progressPosition).sqrMagnitude >= 0.04f)
            ResetProgressCheck();
        else if (Time.time >= progressDeadline)
            return TravelStatus.Blocked;

        return TravelStatus.Moving;
    }

    private abstract class BehaviourState
    {
        public abstract State Id { get; }
        public abstract void Enter(EnemyManager enemy);
        public abstract void Tick(EnemyManager enemy);
    }

    private sealed class SpawnHoldState : BehaviourState
    {
        private float readyAt;
        public override State Id => State.SpawnHold;

        public override void Enter(EnemyManager enemy)
        {
            enemy.StopMoving();
            readyAt = Time.time + 3f;
        }

        public override void Tick(EnemyManager enemy)
        {
            if (Time.time >= readyAt)
                enemy.Enter(enemy.patrolling);
        }
    }

    private sealed class PatrolState : BehaviourState
    {
        public override State Id => State.Patrol;

        public override void Enter(EnemyManager enemy)
        {
            enemy.agent.speed = enemy.patrolSpeed;
            enemy.agent.isStopped = false;
            enemy.patrol.RestartRoute();
        }

        public override void Tick(EnemyManager enemy)
        {
            if (enemy.SeesExplorer())
            {
                enemy.Enter(enemy.detecting);
                return;
            }

            enemy.patrol.Tick();
        }
    }

    private sealed class DetectionState : BehaviourState
    {
        private float readyAt;
        public override State Id => State.Detection;

        public override void Enter(EnemyManager enemy)
        {
            enemy.StopMoving();
            enemy.lastSeenPosition = enemy.explorer.FootPosition;
            readyAt = Time.time + enemy.reactionTime;
        }

        public override void Tick(EnemyManager enemy)
        {
            bool visible = enemy.SeesExplorer();
            if (visible)
                enemy.lastSeenPosition = enemy.explorer.FootPosition;

            if (Time.time < readyAt)
                return;

            if (visible)
            {
                enemy.Enter(enemy.chasing);
                return;
            }

            // Prefer the last visible cell, then try the actual sighting position.
            Vector3 lastSeen = enemy.lastSeenPosition;
            bool hasRoute = enemy.patrol.TryGetCellCenter(lastSeen, out Vector3 center) &&
                            enemy.TryStartTravel(center);

            if (hasRoute || enemy.TryStartTravel(lastSeen))
                enemy.Enter(enemy.searching);
            else
                enemy.Enter(enemy.patrolling);
        }
    }

    private sealed class ChaseState : BehaviourState
    {
        private float nextRepath;
        public override State Id => State.Chase;

        public override void Enter(EnemyManager enemy)
        {
            enemy.lastSeenPosition = enemy.explorer.FootPosition;
            enemy.agent.speed = enemy.chaseSpeed;
            enemy.agent.isStopped = false;
            nextRepath = Time.time;
        }

        public override void Tick(EnemyManager enemy)
        {
            if (!enemy.SeesExplorer())
            {
                enemy.Enter(enemy.patrolling);
                return;
            }

            enemy.lastSeenPosition = enemy.explorer.FootPosition;
            if (enemy.TouchesExplorer() && enemy.explorer.TryCapture())
                return;

            if (Time.time >= nextRepath)
            {
                nextRepath = Time.time + enemy.repathInterval;
                if (!enemy.TryFollowPoint(enemy.lastSeenPosition, out _))
                    enemy.agent.ResetPath();
            }
        }
    }

    private sealed class LuredState : BehaviourState
    {
        private bool waiting;
        private float leaveAt;
        public override State Id => State.Lured;

        public override void Enter(EnemyManager enemy)
        {
            waiting = false;
            enemy.agent.speed = enemy.patrolSpeed;
            enemy.agent.isStopped = false;
        }

        public override void Tick(EnemyManager enemy)
        {
            if (waiting)
            {
                if (Time.time >= leaveAt)
                    enemy.Enter(enemy.patrolling);
                return;
            }

            float radius = Mathf.Max(enemy.lureArrivalRadius, enemy.agent.stoppingDistance + 0.05f);
            TravelStatus status = enemy.CheckTravel(radius);
            if (status == TravelStatus.Blocked)
                enemy.Enter(enemy.patrolling);
            else if (status == TravelStatus.Arrived)
            {
                enemy.StopMoving();
                waiting = true;
                leaveAt = Time.time + enemy.lureWaitSeconds;
            }
        }
    }

    private sealed class ChasePauseState : BehaviourState
    {
        private float resumeAt;
        public override State Id => State.ChasePause;

        public override void Enter(EnemyManager enemy)
        {
            enemy.StopMoving();
            resumeAt = Time.time + enemy.chasePauseSeconds;
        }

        public override void Tick(EnemyManager enemy)
        {
            if (Time.time < resumeAt)
                return;

            if (enemy.SeesExplorer())
                enemy.Enter(enemy.chasing);
            else if (enemy.TryStartTravel(enemy.lastSeenPosition))
                enemy.Enter(enemy.searching);
            else
                enemy.Enter(enemy.patrolling);
        }
    }

    private sealed class SearchLastSeenState : BehaviourState
    {
        public override State Id => State.SearchLastSeen;

        public override void Enter(EnemyManager enemy)
        {
            enemy.agent.speed = enemy.chaseSpeed;
            enemy.agent.isStopped = false;
        }

        public override void Tick(EnemyManager enemy)
        {
            if (enemy.SeesExplorer())
            {
                enemy.Enter(enemy.chasing);
                return;
            }

            if (enemy.CheckTravel(enemy.agent.stoppingDistance + 0.15f) != TravelStatus.Moving)
                enemy.Enter(enemy.patrolling);
        }
    }
}
