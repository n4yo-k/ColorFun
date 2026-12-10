using Fusion;
using UnityEngine;

namespace ColorFun.Networking
{
    public class CharacterSelectNetworkPlayer : NetworkBehaviour
    {
        [Networked] public int SelectedCharacterIndex { get; set; }
        [Networked] public NetworkBool IsReady { get; set; }

        public override void Spawned()
        {
            DontDestroyOnLoad(gameObject);
        }

        [Rpc(RpcSources.InputAuthority, RpcTargets.StateAuthority)]
        public void RPC_SelectCharacter(int index)
        {
            SelectedCharacterIndex = index;
        }

        [Rpc(RpcSources.InputAuthority, RpcTargets.StateAuthority)]
        public void RPC_SetReady(NetworkBool ready)
        {
            IsReady = ready;
        }
    }
}
