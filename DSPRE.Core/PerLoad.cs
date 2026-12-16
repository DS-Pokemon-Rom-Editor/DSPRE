using System;

namespace DSPRE
{
    /// <summary>A value built again after each project load.</summary>
    public sealed class PerLoad<T>
    {
        private readonly Func<T> _make;
        private readonly bool _retryNull;
        private readonly object _gate = new object();
        private string _madeFor;
        private T _value;

        /// <param name="retryNull">Builds it again on every use while it is null.</param>
        public PerLoad(Func<T> make, bool retryNull = false) => (_make, _retryNull) = (make, retryNull);

        public T Value
        {
            get
            {
                lock (_gate)
                {
                    string load = ProjectSession.LoadId;
                    if (_madeFor != load)
                    {
                        _value = _make();
                        _madeFor = _retryNull && _value == null ? null : load;
                    }
                    return _value;
                }
            }
        }

        /// <summary>Made for this load, so Value won't wait.</summary>
        public bool Ready => System.Threading.Volatile.Read(ref _madeFor) == ProjectSession.LoadId;

        public void Forget()
        {
            lock (_gate) _madeFor = null;
        }
    }
}
