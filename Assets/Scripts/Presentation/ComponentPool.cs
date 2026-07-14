using System;
using System.Collections.Generic;
using UnityEngine;

namespace DistrictControl.Presentation
{
    public sealed class ComponentPool<T> where T : Component
    {
        private readonly Queue<T> _free = new();
        private readonly Func<T> _factory;
        private readonly int _capacity;
        private int _created;

        public ComponentPool(int capacity, Func<T> factory)
        {
            _capacity = Mathf.Max(1, capacity);
            _factory = factory ?? throw new ArgumentNullException(nameof(factory));
        }

        public int FreeCount => _free.Count;
        public int CreatedCount => _created;
        public int Capacity => _capacity;
        public int InUseCount => _created - _free.Count;

        public void Prewarm(int count)
        {
            count = Mathf.Clamp(count, 0, _capacity);
            while (_created < count)
                _free.Enqueue(Create());
        }

        public bool TryRent(out T item)
        {
            if (_free.Count > 0)
            {
                item = _free.Dequeue();
                return true;
            }

            if (_created < _capacity)
            {
                item = Create();
                return true;
            }

            item = null;
            return false;
        }

        public void Return(T item)
        {
            if (item == null) return;
            _free.Enqueue(item);
        }

        private T Create()
        {
            _created++;
            return _factory();
        }
    }
}
