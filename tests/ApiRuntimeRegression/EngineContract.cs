using Unity.Entities;

// Managed contracts for the handful of ECS operations the production bus uses.
// Entity identities and Game chirp components still come from the installation.
namespace Unity.Entities
{
    public struct EntityManager
    {
        private sealed class State
        {
            public readonly Dictionary<Entity, Dictionary<Type, object>> Entities = new();
            public int Next;
        }
        private State m_State;
        public Entity CreateEntity(params Type[] components)
        {
            m_State ??= new();
            var entity = new Entity { Index = ++m_State.Next, Version = 1 };
            m_State.Entities[entity] = new();
            foreach (var component in components) m_State.Entities[entity][component] = Activator.CreateInstance(component);
            return entity;
        }
        public bool Exists(Entity entity) => m_State != null && m_State.Entities.ContainsKey(entity);
        public bool HasComponent<T>(Entity entity) => Exists(entity) && m_State.Entities[entity].ContainsKey(typeof(T));
        public T GetComponentData<T>(Entity entity) => (T)m_State.Entities[entity][typeof(T)];
        public void SetComponentData<T>(Entity entity, T value) => m_State.Entities[entity][typeof(T)] = value;
        public void AddComponent<T>(Entity entity) => m_State.Entities[entity][typeof(T)] = default(T);
        public void DestroyEntity(Entity entity) => m_State.Entities.Remove(entity);
        public bool HasBuffer<T>(Entity entity) => HasComponent<DynamicBuffer<T>>(entity);
        public DynamicBuffer<T> GetBuffer<T>(Entity entity, bool readOnly = false) => GetComponentData<DynamicBuffer<T>>(entity);
        public DynamicBuffer<T> AddBuffer<T>(Entity entity)
        {
            var buffer = new DynamicBuffer<T>();
            SetComponentData(entity, buffer);
            return buffer;
        }
    }

    public sealed class DynamicBuffer<T>
    {
        private readonly List<T> m_Items = new();
        public int Length => m_Items.Count;
        public T this[int index] { get => m_Items[index]; set => m_Items[index] = value; }
        public void Add(T item) => m_Items.Add(item);
        public void Clear() => m_Items.Clear();
        public void RemoveAt(int index) => m_Items.RemoveAt(index);
    }
}
