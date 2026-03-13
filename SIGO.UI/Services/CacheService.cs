using System;
using System.Collections.Generic;
using System.Linq;

namespace SIGO.UI.Services
{
    /// <summary>
    /// Serviço de cache com suporte a TTL (Time To Live)
    /// Armazena dados temporariamente para reduzir consultas ao banco de dados
    /// </summary>
    public class CacheService
    {
        private class CacheEntry<T>
        {
            public T Value { get; set; } = default!;
            public DateTime ExpirationTime { get; set; }
            public bool IsExpired => DateTime.UtcNow > ExpirationTime;
        }

        private readonly Dictionary<string, object> _cache = new();
        private readonly Dictionary<string, TimeSpan> _ttlMap = new();

        public static CacheService Instance { get; } = new CacheService();

        private CacheService() { }

        /// <summary>
        /// Adiciona ou atualiza um valor no cache com TTL específico
        /// </summary>
        public void Set<T>(string key, T value, TimeSpan ttl)
        {
            if (string.IsNullOrWhiteSpace(key))
                throw new ArgumentException("Cache key cannot be null or empty", nameof(key));

            var entry = new CacheEntry<T>
            {
                Value = value,
                ExpirationTime = DateTime.UtcNow.Add(ttl)
            };

            lock (_cache)
            {
                _cache[key] = entry;
                _ttlMap[key] = ttl;
            }
        }

        /// <summary>
        /// Recupera um valor do cache, retornando false se não existir ou estar expirado
        /// </summary>
        public bool TryGet<T>(string key, out T value)
        {
            value = default!;

            lock (_cache)
            {
                if (!_cache.TryGetValue(key, out var obj))
                    return false;

                if (obj is CacheEntry<T> entry && !entry.IsExpired)
                {
                    value = entry.Value;
                    return true;
                }

                // Remove expirado
                _cache.Remove(key);
                _ttlMap.Remove(key);
                return false;
            }
        }

        /// <summary>
        /// Recupera um valor do cache com fallback para função de carregamento
        /// </summary>
        public T GetOrLoad<T>(string key, Func<T> loader, TimeSpan ttl)
        {
            if (TryGet(key, out T value))
                return value;

            value = loader();
            Set(key, value, ttl);
            return value;
        }

        /// <summary>
        /// Verifica se uma chave existe e não está expirada
        /// </summary>
        public bool Contains(string key)
        {
            lock (_cache)
            {
                if (!_cache.TryGetValue(key, out var obj))
                    return false;

                // Verifica se é expirado (genérico)
                var isExpiredProp = obj.GetType().GetProperty("IsExpired");
                if (isExpiredProp?.GetValue(obj) is bool isExpired && isExpired)
                {
                    _cache.Remove(key);
                    _ttlMap.Remove(key);
                    return false;
                }

                return true;
            }
        }

        /// <summary>
        /// Remove uma chave específica do cache
        /// </summary>
        public void Remove(string key)
        {
            lock (_cache)
            {
                _cache.Remove(key);
                _ttlMap.Remove(key);
            }
        }

        /// <summary>
        /// Limpa todo o cache
        /// </summary>
        public void Clear()
        {
            lock (_cache)
            {
                _cache.Clear();
                _ttlMap.Clear();
            }
        }

        /// <summary>
        /// Remove todas as entradas expiradas do cache
        /// </summary>
        public void RemoveExpired()
        {
            lock (_cache)
            {
                var expiredKeys = _cache
                    .Where(kvp =>
                    {
                        var isExpiredProp = kvp.Value.GetType().GetProperty("IsExpired");
                        return isExpiredProp?.GetValue(kvp.Value) is bool isExpired && isExpired;
                    })
                    .Select(kvp => kvp.Key)
                    .ToList();

                foreach (var key in expiredKeys)
                {
                    _cache.Remove(key);
                    _ttlMap.Remove(key);
                }
            }
        }

        /// <summary>
        /// Retorna o número de entradas no cache (incluindo expiradas)
        /// </summary>
        public int Count => _cache.Count;
    }
}
