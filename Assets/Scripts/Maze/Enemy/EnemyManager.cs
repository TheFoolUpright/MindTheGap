using UnityEngine;
using UnityEngine.AI;

[RequireComponent(typeof(NavMeshAgent), typeof(EnemyPatrol))]
public class EnemyManager : MonoBehaviour
{
    public enum State { SpawnHold, Patrol, Detection, Chase }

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

    private readonly RaycastHit[] hits = new RaycastHit[32];
    private readonly SpawnHoldState spawnHold = new SpawnHoldState();
    private readonly PatrolState patrolling = new PatrolState();
    private readonly DetectionState detecting = new DetectionState();
    private readonly ChaseState chasing = new ChaseState();
    private BehaviourState active;
    private NavMeshAgent agent;
    private EnemyPatrol patrol;
    private ExplorerCaptureTarget explorer;
    private NavMeshPath chasePath;
    private NavMeshQueryFilter filter;
    private float patrolSpeed;

    private void Awake()
    {
        agent = GetComponent<NavMeshAgent>();
        patrol = GetComponent<EnemyPatrol>();
        patrolSpeed = agent.speed;
        chasePath = new NavMeshPath();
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

    private void Enter(BehaviourState next)
    {
        active = next;
        currentState = next.Id;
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
        return enemyBottom <= explorer.HeadPosition.y && enemyBottom + agent.height >= feet.y &&
               offset.x * offset.x + offset.z * offset.z <= catchDistance * catchDistance;
    }

    private void UpdateChasePath()
    {
        // Sample beside the tracked headset, including room-scale movement.
        if (NavMesh.SamplePosition(explorer.FootPosition, out NavMeshHit hit, agent.radius + 0.2f, filter)
            && agent.CalculatePath(hit.position, chasePath)
            && chasePath.status == NavMeshPathStatus.PathComplete && agent.SetPath(chasePath))
            return;

        agent.ResetPath();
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
            readyAt = Time.time + enemy.reactionTime;
        }

        public override void Tick(EnemyManager enemy)
        {
            if (!enemy.SeesExplorer())
                enemy.Enter(enemy.patrolling);
            else if (Time.time >= readyAt)
                enemy.Enter(enemy.chasing);
        }
    }

    private sealed class ChaseState : BehaviourState
    {
        private float nextRepath;
        public override State Id => State.Chase;

        public override void Enter(EnemyManager enemy)
        {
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

            if (enemy.TouchesExplorer() && enemy.explorer.TryCapture())
                return;

            if (Time.time >= nextRepath)
            {
                nextRepath = Time.time + enemy.repathInterval;
                enemy.UpdateChasePath();
            }
        }
    }
}
