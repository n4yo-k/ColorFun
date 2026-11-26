using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

#if !FUSION_WEAVER && !PHOTON_FUSION
namespace Fusion
{
    [AttributeUsage(AttributeTargets.Property | AttributeTargets.Field)]
    public class NetworkedAttribute : Attribute
    {
    }

    [AttributeUsage(AttributeTargets.Property | AttributeTargets.Field)]
    public class CapacityAttribute : Attribute
    {
        public int Capacity { get; }
        public CapacityAttribute(int capacity) => Capacity = capacity;
    }

    [AttributeUsage(AttributeTargets.Method)]
    public class RpcAttribute : Attribute
    {
        public RpcTargets Sources { get; set; }
        public RpcTargets Targets { get; set; }
        public RpcAttribute(RpcTargets sources = RpcTargets.All, RpcTargets targets = RpcTargets.All)
        {
            Sources = sources;
            Targets = targets;
        }
    }

    public enum RpcTargets
    {
        All,
        StateAuthority,
        InputAuthority,
        Proxies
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
        public override string ToString() => $"Player:{PlayerId}";
        public static implicit operator PlayerRef(int id) => new PlayerRef(id);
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
        public bool IsSet(byte button) => (_bits & (1u << button)) != 0;
        public void Set(byte button, bool value)
        {
            if (value) _bits |= (1u << button);
            else _bits &= ~(1u << button);
        }
    }

    public interface INetworkInput { }

    public class NetworkArray<T> : IEnumerable<T>
    {
        private readonly T[] _data;
        public int Length => _data.Length;

        public NetworkArray() : this(64) { }
        public NetworkArray(int capacity)
        {
            _data = new T[capacity];
        }

        public T this[int index]
        {
            get => _data[index];
            set => _data[index] = value;
        }

        public void Set(int index, T value)
        {
            _data[index] = value;
        }

        public T Get(int index) => _data[index];

        public IEnumerator<T> GetEnumerator() => ((IEnumerable<T>)_data).GetEnumerator();
        IEnumerator IEnumerable.GetEnumerator() => _data.GetEnumerator();
    }

    public class NetworkObject : MonoBehaviour
    {
        public bool HasStateAuthority => true;
        public bool HasInputAuthority => true;
        public PlayerRef InputAuthority { get; set; } = 0;
        public PlayerRef StateAuthority { get; set; } = 0;
        public NetworkRunner Runner => NetworkRunner.ActiveRunner;
    }

    public class NetworkRunner : MonoBehaviour
    {
        public static NetworkRunner ActiveRunner { get; private set; }
        public float DeltaTime => Time.deltaTime;
        public bool IsServer => true;
        public bool IsSharedModeMasterClient => true;

        private void Awake()
        {
            if (ActiveRunner == null) ActiveRunner = this;
        }

        public NetworkObject Spawn(NetworkObject prefab, Vector3 position, Quaternion rotation, PlayerRef? inputAuthority = null)
        {
            NetworkObject obj = Instantiate(prefab, position, rotation);
            if (inputAuthority.HasValue) obj.InputAuthority = inputAuthority.Value;
            return obj;
        }

        public void Despawn(NetworkObject obj)
        {
            if (obj != null) Destroy(obj.gameObject);
        }
    }

    public class NetworkBehaviour : MonoBehaviour
    {
        private NetworkObject _networkObject;
        public NetworkObject Object
        {
            get
            {
                if (_networkObject == null) _networkObject = GetComponent<NetworkObject>() ?? gameObject.AddComponent<NetworkObject>();
                return _networkObject;
            }
        }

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

        public virtual void Spawned() { }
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
            input = default;
            return false;
        }
    }
}
#endif
