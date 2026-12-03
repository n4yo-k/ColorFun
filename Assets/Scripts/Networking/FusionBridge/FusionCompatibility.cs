using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

#if !FUSION_WEAVER && !PHOTON_FUSION
namespace Fusion
{
    [AttributeUsage(AttributeTargets.Property | AttributeTargets.Field)]
    public class NetworkedAttribute : Attribute { }

    [AttributeUsage(AttributeTargets.Property | AttributeTargets.Field)]
    public class CapacityAttribute : Attribute
    {
        public int Capacity { get; }
        public CapacityAttribute(int capacity) => Capacity = capacity;
    }

    public enum RpcSources
    {
        All,
        StateAuthority,
        InputAuthority,
        Proxies
    }

    public enum RpcTargets
    {
        All,
        StateAuthority,
        InputAuthority,
        Proxies
    }

    [AttributeUsage(AttributeTargets.Method)]
    public class RpcAttribute : Attribute
    {
        public RpcSources Sources { get; set; }
        public RpcTargets Targets { get; set; }
        public RpcAttribute(RpcSources sources = RpcSources.All, RpcTargets targets = RpcTargets.All)
        {
            Sources = sources;
            Targets = targets;
        }
    }

    [AttributeUsage(AttributeTargets.Parameter)]
    public class RpcTargetAttribute : Attribute { }

    [Serializable]
    public struct NetworkPrefabRef : IEquatable<NetworkPrefabRef>
    {
        public GameObject Prefab;
        public bool IsValid => Prefab != null;
        public static NetworkPrefabRef Empty => default;
        public bool Equals(NetworkPrefabRef other) => Prefab == other.Prefab;
        public override bool Equals(object obj) => obj is NetworkPrefabRef other && Equals(other);
        public override int GetHashCode() => Prefab != null ? Prefab.GetHashCode() : 0;
        public static implicit operator NetworkPrefabRef(GameObject go) => new NetworkPrefabRef { Prefab = go };
    }

    public struct PlayerRef : IEquatable<PlayerRef>
    {
        public int PlayerId { get; }
        public PlayerRef(int id) => PlayerId = id;
        public static PlayerRef None => new PlayerRef(-1);
        public bool IsValid => PlayerId >= 0;
        public bool Equals(PlayerRef other) => PlayerId == other.PlayerId;
        public override bool Equals(object obj) => obj is PlayerRef p && Equals(p);
        public override int GetHashCode() => PlayerId;
        public override string ToString() => IsValid ? $"Player {PlayerId + 1}" : "None";
        public static bool operator ==(PlayerRef a, PlayerRef b) => a.PlayerId == b.PlayerId;
        public static bool operator !=(PlayerRef a, PlayerRef b) => a.PlayerId != b.PlayerId;
        public static implicit operator PlayerRef(int id) => new PlayerRef(id);
    }

    public struct _32 { }

    public struct NetworkString<TSize> : IEquatable<NetworkString<TSize>>
    {
        private string _value;
        public string Value => _value ?? string.Empty;
        public override string ToString() => Value;
        public bool Equals(NetworkString<TSize> other) => string.Equals(Value, other.Value, StringComparison.Ordinal);
        public override bool Equals(object obj) => obj is NetworkString<TSize> other && Equals(other);
        public override int GetHashCode() => Value.GetHashCode();
        public static implicit operator string(NetworkString<TSize> ns) => ns.Value;
        public static implicit operator NetworkString<TSize>(string s) => new NetworkString<TSize> { _value = s ?? string.Empty };
    }

    public struct NetworkBool : IEquatable<NetworkBool>
    {
        private byte _value;
        public NetworkBool(bool val) => _value = (byte)(val ? 1 : 0);
        public static implicit operator bool(NetworkBool nb) => nb._value != 0;
        public static implicit operator NetworkBool(bool b) => new NetworkBool(b);
        public bool Equals(NetworkBool other) => _value == other._value;
        public override bool Equals(object obj) => obj is NetworkBool nb && Equals(nb);
        public override int GetHashCode() => _value.GetHashCode();
        public override string ToString() => (_value != 0).ToString();
    }

    public struct NetworkButtons
    {
        private uint _bits;
        public bool IsSet(int button) => (_bits & (1u << button)) != 0;
        public void Set(int button, bool value)
        {
            if (value) _bits |= (1u << button);
            else _bits &= ~(1u << button);
        }
        public bool WasPressed(NetworkButtons previous, int button) => IsSet(button) && !previous.IsSet(button);
        public bool WasReleased(NetworkButtons previous, int button) => !IsSet(button) && previous.IsSet(button);
    }

    public interface INetworkInput { }

    public struct NetworkInput
    {
        internal sealed class InputBox { public INetworkInput Value; }
        private InputBox _box;

        internal static NetworkInput Create() => new NetworkInput { _box = new InputBox() };

        public void Set<T>(T input) where T : struct, INetworkInput
        {
            if (_box == null) _box = new InputBox();
            _box.Value = input;
        }

        public bool TryGet<T>(out T input) where T : struct, INetworkInput
        {
            if (_box != null && _box.Value is T typed)
            {
                input = typed;
                return true;
            }
            input = default;
            return false;
        }
    }

    public struct TickTimer
    {
        private float _endTime;
        private bool _isRunning;

        public static TickTimer None => default;
        public bool IsRunning => _isRunning;

        public static TickTimer CreateFromSeconds(NetworkRunner runner, float delayInSeconds)
        {
            float now = runner != null ? runner.SimulationTime : Time.time;
            return new TickTimer
            {
                _endTime = now + Mathf.Max(0f, delayInSeconds),
                _isRunning = true
            };
        }

        public bool Expired(NetworkRunner runner)
        {
            if (!_isRunning) return false;
            float now = runner != null ? runner.SimulationTime : Time.time;
            return now >= _endTime;
        }

        public bool ExpiredOrNotRunning(NetworkRunner runner) => !_isRunning || Expired(runner);

        public float? RemainingTime(NetworkRunner runner)
        {
            if (!_isRunning) return null;
            float now = runner != null ? runner.SimulationTime : Time.time;
            return Mathf.Max(0f, _endTime - now);
        }
    }

    public class NetworkArray<T> : IEnumerable<T>
    {
        private readonly T[] _data;
        public int Length => _data.Length;
        public int Version { get; private set; }

        public NetworkArray() : this(64) { }
        public NetworkArray(int capacity)
        {
            _data = new T[capacity];
        }

        public T this[int index]
        {
            get => _data[index];
            set
            {
                _data[index] = value;
                Version++;
            }
        }

        public void Set(int index, T value)
        {
            _data[index] = value;
            Version++;
        }

        public T Get(int index) => _data[index];

        public IEnumerator<T> GetEnumerator() => ((IEnumerable<T>)_data).GetEnumerator();
        IEnumerator IEnumerable.GetEnumerator() => _data.GetEnumerator();
    }

    public class ChangeDetector
    {
        public enum Source
        {
            SimulationState,
            SnapshotFrom
        }

        private readonly Dictionary<PropertyInfo, object> _snapshots = new Dictionary<PropertyInfo, object>();
        private readonly Dictionary<PropertyInfo, int> _arrayVersions = new Dictionary<PropertyInfo, int>();
        private readonly List<string> _changedBuffer = new List<string>();
        private bool _initialized;

        public IEnumerable<string> DetectChanges(NetworkBehaviour behaviour)
        {
            _changedBuffer.Clear();
            if (behaviour == null) return _changedBuffer;

            PropertyInfo[] props = behaviour.GetType().GetProperties(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            for (int i = 0; i < props.Length; i++)
            {
                PropertyInfo prop = props[i];
                if (!Attribute.IsDefined(prop, typeof(NetworkedAttribute))) continue;

                object currentValue = prop.GetValue(behaviour);

                // Soporte para detección de cambios en NetworkArray<T> vía Version
                if (currentValue != null)
                {
                    PropertyInfo versionProp = currentValue.GetType().GetProperty("Version");
                    if (versionProp != null)
                    {
                        int ver = (int)versionProp.GetValue(currentValue);
                        if (!_arrayVersions.TryGetValue(prop, out int prevVer))
                        {
                            _arrayVersions[prop] = ver;
                            if (_initialized) _changedBuffer.Add(prop.Name);
                        }
                        else if (prevVer != ver)
                        {
                            _arrayVersions[prop] = ver;
                            _changedBuffer.Add(prop.Name);
                        }
                        continue;
                    }
                }

                if (!_snapshots.TryGetValue(prop, out object prevValue))
                {
                    _snapshots[prop] = currentValue;
                    if (_initialized) _changedBuffer.Add(prop.Name);
                }
                else if (!Equals(prevValue, currentValue))
                {
                    _snapshots[prop] = currentValue;
                    _changedBuffer.Add(prop.Name);
                }
            }

            _initialized = true;
            return _changedBuffer;
        }
    }

    public enum HitOptions
    {
        None = 0,
        IncludePhysX = 1,
        IgnoreInputAuthority = 2
    }

    public class HitboxRoot : MonoBehaviour { }

    public class Hitbox : MonoBehaviour
    {
        public HitboxRoot Root { get; private set; }

        private void Awake()
        {
            Root = GetComponentInParent<HitboxRoot>();
        }
    }

    public struct LagCompensatedHit
    {
        public Hitbox Hitbox;
        public Collider Collider;
        public Vector3 Point;
        public Vector3 Normal;
        public float Distance;
        public GameObject GameObject => Hitbox != null ? Hitbox.gameObject : (Collider != null ? Collider.gameObject : null);
    }

    public class LagCompensationSimulator
    {
        public int OverlapSphere(
            Vector3 origin,
            float radius,
            PlayerRef player,
            List<LagCompensatedHit> hits,
            int layerMask = -1,
            HitOptions options = HitOptions.IncludePhysX)
        {
            hits.Clear();
            Collider[] colliders = Physics.OverlapSphere(origin, radius, layerMask);
            for (int i = 0; i < colliders.Length; i++)
            {
                Collider col = colliders[i];
                if (col == null) continue;

                Hitbox hitbox = col.GetComponent<Hitbox>() ?? col.GetComponentInChildren<Hitbox>();
                if (hitbox == null)
                {
                    HitboxRoot root = col.GetComponentInParent<HitboxRoot>();
                    if (root != null) hitbox = root.GetComponentInChildren<Hitbox>();
                }

                hits.Add(new LagCompensatedHit
                {
                    Hitbox = hitbox,
                    Collider = col,
                    Point = col.ClosestPoint(origin),
                    Normal = (col.transform.position - origin).normalized,
                    Distance = Vector3.Distance(origin, col.transform.position)
                });
            }
            return hits.Count;
        }
    }

    [RequireComponent(typeof(CharacterController))]
    public class NetworkCharacterController : NetworkBehaviour
    {
        [Header("Character Controller Settings")]
        public float gravity = -24.0f;
        public float jumpImpulse = 9.0f;
        public float acceleration = 45.0f;
        public float braking = 25.0f;
        public float maxSpeed = 8.0f;
        public float rotationSpeed = 15.0f;

        [Networked] public Vector3 Velocity { get; set; }
        [Networked] public NetworkBool Grounded { get; set; }

        private CharacterController _cc;

        private void Awake()
        {
            _cc = GetComponent<CharacterController>();
        }

        public void Move(Vector3 direction)
        {
            if (_cc == null) _cc = GetComponent<CharacterController>();
            if (_cc == null || !_cc.enabled) return;

            float dt = Runner != null ? Runner.DeltaTime : Time.fixedDeltaTime;
            Vector3 vel = Velocity;

            Vector3 planarDir = new Vector3(direction.x, 0f, direction.z);
            if (planarDir.sqrMagnitude > 1f) planarDir.Normalize();

            Vector3 horizontalVel = new Vector3(vel.x, 0f, vel.z);
            if (planarDir.sqrMagnitude > 0.001f)
            {
                Vector3 targetVel = planarDir * maxSpeed;
                horizontalVel = Vector3.MoveTowards(horizontalVel, targetVel, acceleration * dt);

                Quaternion targetRot = Quaternion.LookRotation(planarDir, Vector3.up);
                transform.rotation = Quaternion.Slerp(transform.rotation, targetRot, rotationSpeed * dt);
            }
            else
            {
                horizontalVel = Vector3.MoveTowards(horizontalVel, Vector3.zero, braking * dt);
            }

            if (_cc.isGrounded && vel.y < 0f)
            {
                vel.y = -2f;
            }
            else
            {
                vel.y += gravity * dt;
            }

            vel.x = horizontalVel.x;
            vel.z = horizontalVel.z;

            _cc.Move(vel * dt);
            Velocity = vel;
            Grounded = _cc.isGrounded;
        }

        public void Jump(bool ignoreGrounded = false, float? overrideImpulse = null)
        {
            if (!ignoreGrounded && !Grounded) return;
            Vector3 vel = Velocity;
            vel.y = overrideImpulse ?? jumpImpulse;
            Velocity = vel;
            Grounded = false;
        }

        public void Teleport(Vector3? position = null, Quaternion? rotation = null)
        {
            if (_cc == null) _cc = GetComponent<CharacterController>();
            bool wasEnabled = _cc != null && _cc.enabled;
            if (_cc != null) _cc.enabled = false;

            if (position.HasValue) transform.position = position.Value;
            if (rotation.HasValue) transform.rotation = rotation.Value;

            Velocity = Vector3.zero;
            if (_cc != null) _cc.enabled = wasEnabled;
        }
    }

    public class NetworkObject : MonoBehaviour
    {
        public bool IsValid => this != null && gameObject != null;
        public bool HasStateAuthority => true;
        public bool HasInputAuthority => true;
        public PlayerRef InputAuthority { get; set; } = new PlayerRef(0);
        public PlayerRef StateAuthority { get; set; } = new PlayerRef(0);
        public NetworkRunner Runner => NetworkRunner.ActiveRunner;
    }

    public interface INetworkRunnerCallbacks
    {
        void OnPlayerJoined(NetworkRunner runner, PlayerRef player);
        void OnPlayerLeft(NetworkRunner runner, PlayerRef player);
        void OnInput(NetworkRunner runner, NetworkInput input);
    }

    public class NetworkRunner : MonoBehaviour
    {
        public static NetworkRunner ActiveRunner { get; private set; }
        public float DeltaTime => Time.fixedDeltaTime;
        public float SimulationTime => Time.time;
        public int Tick => Mathf.FloorToInt(Time.time / Mathf.Max(0.001f, Time.fixedDeltaTime));
        public bool IsServer => true;
        public bool IsRunning => gameObject.activeInHierarchy;
        public PlayerRef LocalPlayer => new PlayerRef(0);
        public LagCompensationSimulator LagCompensation { get; } = new LagCompensationSimulator();

        private readonly List<INetworkRunnerCallbacks> _callbacks = new List<INetworkRunnerCallbacks>();
        private readonly HashSet<INetworkRunnerCallbacks> _notifiedJoinCallbacks = new HashSet<INetworkRunnerCallbacks>();
        private readonly Dictionary<PlayerRef, NetworkObject> _playerObjects = new Dictionary<PlayerRef, NetworkObject>();
        private NetworkInput _cachedInput;
        private bool _started;

        private void Awake()
        {
            if (ActiveRunner == null) ActiveRunner = this;
        }

        private void Start()
        {
            _started = true;
            CollectCallbacks();
            NotifyLocalPlayerJoined();
        }

        public void AddCallbacks(INetworkRunnerCallbacks callback)
        {
            if (callback != null && !_callbacks.Contains(callback))
            {
                _callbacks.Add(callback);
                if (_started && _notifiedJoinCallbacks.Add(callback))
                {
                    callback.OnPlayerJoined(this, LocalPlayer);
                }
            }
        }

        private void CollectCallbacks()
        {
            var found = FindObjectsByType<MonoBehaviour>();
            for (int i = 0; i < found.Length; i++)
            {
                if (found[i] is INetworkRunnerCallbacks cb && !_callbacks.Contains(cb))
                    _callbacks.Add(cb);
            }
        }

        private void NotifyLocalPlayerJoined()
        {
            for (int i = 0; i < _callbacks.Count; i++)
            {
                var cb = _callbacks[i];
                if (cb != null && _notifiedJoinCallbacks.Add(cb))
                {
                    cb.OnPlayerJoined(this, LocalPlayer);
                }
            }
        }

        private void FixedUpdate()
        {
            if (_callbacks.Count == 0)
            {
                CollectCallbacks();
                NotifyLocalPlayerJoined();
            }
            _cachedInput = NetworkInput.Create();
            for (int i = 0; i < _callbacks.Count; i++)
            {
                _callbacks[i]?.OnInput(this, _cachedInput);
            }
        }

        internal bool TryGetCurrentInput<T>(out T input) where T : struct, INetworkInput
        {
            return _cachedInput.TryGet(out input);
        }

        public void SetPlayerObject(PlayerRef player, NetworkObject obj)
        {
            _playerObjects[player] = obj;
        }

        public bool TryGetPlayerObject(PlayerRef player, out NetworkObject obj)
        {
            return _playerObjects.TryGetValue(player, out obj);
        }

        public NetworkObject Spawn(NetworkPrefabRef prefab, Vector3? position = null, Quaternion? rotation = null, PlayerRef? inputAuthority = null)
        {
            if (!prefab.IsValid) return null;
            GameObject go = Instantiate(prefab.Prefab, position ?? Vector3.zero, rotation ?? Quaternion.identity);
            NetworkObject obj = go.GetComponent<NetworkObject>() ?? go.AddComponent<NetworkObject>();
            if (inputAuthority.HasValue) obj.InputAuthority = inputAuthority.Value;

            var behaviours = go.GetComponentsInChildren<NetworkBehaviour>(true);
            for (int i = 0; i < behaviours.Length; i++) behaviours[i].Spawned();
            return obj;
        }

        public T Spawn<T>(T prefab, Vector3? position = null, Quaternion? rotation = null, PlayerRef? inputAuthority = null) where T : NetworkBehaviour
        {
            if (prefab == null) return null;
            T instance = Instantiate(prefab, position ?? Vector3.zero, rotation ?? Quaternion.identity);
            NetworkObject obj = instance.GetComponent<NetworkObject>() ?? instance.gameObject.AddComponent<NetworkObject>();
            if (inputAuthority.HasValue) obj.InputAuthority = inputAuthority.Value;

            var behaviours = instance.GetComponentsInChildren<NetworkBehaviour>(true);
            for (int i = 0; i < behaviours.Length; i++) behaviours[i].Spawned();
            return instance;
        }

        public void Despawn(NetworkObject obj)
        {
            if (obj == null) return;
            var behaviours = obj.GetComponentsInChildren<NetworkBehaviour>(true);
            for (int i = 0; i < behaviours.Length; i++) behaviours[i].Despawned(this, true);
            Destroy(obj.gameObject);
        }
    }

    public class NetworkBehaviour : MonoBehaviour
    {
        private NetworkObject _networkObject;
        private bool _spawnedCalledInBridge;

        public NetworkObject Object
        {
            get
            {
                if (_networkObject == null)
                    _networkObject = GetComponent<NetworkObject>() ?? gameObject.AddComponent<NetworkObject>();
                return _networkObject;
            }
        }

        public bool HasStateAuthority => Object.HasStateAuthority;
        public bool HasInputAuthority => Object.HasInputAuthority;

        public NetworkRunner Runner
        {
            get
            {
                var r = Object.Runner ?? NetworkRunner.ActiveRunner;
                if (r == null)
                {
                    r = UnityEngine.Object.FindAnyObjectByType<NetworkRunner>();
                    if (r == null)
                    {
                        var go = new GameObject("NetworkRunner_Auto");
                        r = go.AddComponent<NetworkRunner>();
                    }
                }
                return r;
            }
        }

        protected virtual void Start()
        {
            if (!_spawnedCalledInBridge)
            {
                _spawnedCalledInBridge = true;
                Spawned();
            }
        }

        public ChangeDetector GetChangeDetector(ChangeDetector.Source source, bool copyInitialState = true)
        {
            var detector = new ChangeDetector();
            if (copyInitialState) detector.DetectChanges(this);
            return detector;
        }

        public virtual void Spawned() { _spawnedCalledInBridge = true; }
        public virtual void Despawned(NetworkRunner runner, bool hasState) { }
        public virtual void FixedUpdateNetwork() { }
        public virtual void Render() { }

        protected virtual void Update()
        {
            Render();
        }

        protected virtual void FixedUpdate()
        {
            FixedUpdateNetwork();
        }

        public bool GetInput<T>(out T input) where T : struct, INetworkInput
        {
            if (Runner != null) return Runner.TryGetCurrentInput(out input);
            input = default;
            return false;
        }
    }
}
#endif
