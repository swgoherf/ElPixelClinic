using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Profiles.Application.Common.Interfaces;
using Profiles.Application.DTOs.DoctorDtos;
using StackExchange.Redis;

namespace Profiles.Infrastructure.Cache;

public class RedisDoctorCacheService : IDoctorCacheService
{
    private readonly IConnectionMultiplexer? _redis;
    private readonly ILogger<RedisDoctorCacheService> _logger;
    private readonly TimeSpan _defaultTtl;
    private readonly bool _isEnabled;
    private const string KeyPrefix = "doctors:cards:";

    public RedisDoctorCacheService(
        IConfiguration configuration,
        ILogger<RedisDoctorCacheService> logger,
        IConnectionMultiplexer? redis = null)
    {
        _logger = logger;
        _redis = redis;

        var isEnabledStr = configuration["Redis:Enabled"];
        _isEnabled = !string.Equals(isEnabledStr, "false", StringComparison.OrdinalIgnoreCase);

        var ttlStr = configuration["Redis:DefaultTtlMinutes"];
        var ttlMinutes = int.TryParse(ttlStr, out var parsedTtl) ? parsedTtl : 60;
        _defaultTtl = TimeSpan.FromMinutes(ttlMinutes);
    }

    public async Task<IEnumerable<DoctorCardResponseDto>?> GetCardsAsync(DoctorFilterParameters filters, CancellationToken cancellationToken = default)
    {
        if (_redis is null || !_isEnabled)
        {
            return null;
        }

        try
        {
            var db = _redis.GetDatabase();
            var key = BuildKey(filters);
            var value = await db.StringGetAsync(key);

            if (value.IsNullOrEmpty)
            {
                return null;
            }

            return JsonSerializer.Deserialize<List<DoctorCardResponseDto>>((string)value!);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to get doctor cards from Redis cache. Falling back to database.");
            return null;
        }
    }

    public async Task SetCardsAsync(DoctorFilterParameters filters, IEnumerable<DoctorCardResponseDto> cards, TimeSpan? ttl = null, CancellationToken cancellationToken = default)
    {
        if (_redis is null || !_isEnabled)
        {
            return;
        }

        try
        {
            var db = _redis.GetDatabase();
            var key = BuildKey(filters);
            var json = JsonSerializer.Serialize(cards);
            var expiry = ttl ?? _defaultTtl;

            await db.StringSetAsync(key, json, expiry);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to set doctor cards in Redis cache.");
        }
    }

    public async Task InvalidateAllAsync(CancellationToken cancellationToken = default)
    {
        if (_redis is null || !_isEnabled)
        {
            return;
        }

        try
        {
            var db = _redis.GetDatabase();
            var endpoints = _redis.GetEndPoints();

            foreach (var endpoint in endpoints)
            {
                var server = _redis.GetServer(endpoint);
                if (!server.IsConnected)
                {
                    continue;
                }

                var keys = server.Keys(pattern: $"{KeyPrefix}*").ToArray();
                if (keys.Length > 0)
                {
                    await db.KeyDeleteAsync(keys);
                    _logger.LogInformation("Invalidated {Count} doctor cards cache keys in Redis", keys.Length);
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to invalidate doctor cards cache in Redis.");
        }
    }

    private static string BuildKey(DoctorFilterParameters filters)
    {
        var fn = string.IsNullOrWhiteSpace(filters.FullName) ? "all" : filters.FullName.Trim().ToLowerInvariant();
        var sp = string.IsNullOrWhiteSpace(filters.Specialization) ? "all" : filters.Specialization.Trim().ToLowerInvariant();
        var off = filters.OfficeId?.ToString() ?? "all";

        return $"{KeyPrefix}fn={fn}:sp={sp}:off={off}";
    }
}
