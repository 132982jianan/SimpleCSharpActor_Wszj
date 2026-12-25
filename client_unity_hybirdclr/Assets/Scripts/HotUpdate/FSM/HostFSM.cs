namespace SimpleRustActor.HotUpdate.FSM
{
    public enum HostActionState
    {
        Idle = 0,
        Move = 1,
        Attack = 2,
        DodgeRoll = 3,
        Cast = 4,
        Stun = 5,
        Dead = 6,
    }

    /*
     功能：本地主角动作状态机（参考 work_wushen_client HostFSM），管控移动、连招施法、翻滚硬直、受控与死亡态切换。
     */
    public sealed class HostFSM
    {
        public HostActionState CurrentState { get; private set; } = HostActionState.Idle;
        private float _stateElapsed;

        public bool IsDead
        {
            get { return CurrentState == HostActionState.Dead; }
        }

        public void Reset()
        {
            CurrentState = HostActionState.Idle;
            _stateElapsed = 0f;
        }

        public void Transition(HostActionState nextState)
        {
            if (CurrentState == HostActionState.Dead && nextState != HostActionState.Idle)
            {
                return;
            }
            if (CurrentState != nextState)
            {
                CurrentState = nextState;
                _stateElapsed = 0f;
            }
        }

        public void Tick(float deltaTime)
        {
            _stateElapsed += deltaTime;
            if ((CurrentState == HostActionState.Attack || CurrentState == HostActionState.DodgeRoll) && _stateElapsed >= 0.45f)
            {
                CurrentState = HostActionState.Idle;
                _stateElapsed = 0f;
            }
        }
    }
}
