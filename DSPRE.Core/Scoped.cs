using System;
using System.Threading;

namespace DSPRE
{
    /// <summary>A value set on this thread until the scope returned by Use is disposed.</summary>
    public sealed class Scoped<T>
    {
        private readonly ThreadLocal<T> _value = new ThreadLocal<T>();

        public T Value => _value.Value;

        public IDisposable Use(T value)
        {
            T before = _value.Value;
            _value.Value = value;
            return new OnDispose(() => _value.Value = before);
        }
    }
}
