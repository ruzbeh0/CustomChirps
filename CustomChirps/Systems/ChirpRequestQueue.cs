using System.Collections.Concurrent;

namespace CustomChirps.Systems
{
    // Producers can be worker threads. Reset and dequeue belong to the main
    // thread, so a load cannot interleave with processing a dequeued request.
    internal sealed class ChirpRequestQueue<T>
    {
        private readonly object m_Gate = new object();
        private readonly ConcurrentQueue<T> m_Queue = new ConcurrentQueue<T>();
        private bool m_Accepting;

        internal bool Enqueue(T request)
        {
            lock (m_Gate)
            {
                if (!m_Accepting) return false;
                m_Queue.Enqueue(request);
                return true;
            }
        }

        internal bool TryDequeue(out T request)
        {
            lock (m_Gate)
            {
                if (!m_Accepting || m_Queue.Count == 0) { request = default; return false; }
                return m_Queue.TryDequeue(out request);
            }
        }

        internal void Reset(bool accepting)
        {
            lock (m_Gate)
            {
                m_Accepting = accepting;
                while (m_Queue.TryDequeue(out _)) { }
            }
        }

        internal void SetAccepting(bool accepting)
        {
            lock (m_Gate)
            {
                m_Accepting = accepting;
                if (!accepting) while (m_Queue.TryDequeue(out _)) { }
            }
        }

        internal int Count { get { lock (m_Gate) return m_Queue.Count; } }
    }
}
