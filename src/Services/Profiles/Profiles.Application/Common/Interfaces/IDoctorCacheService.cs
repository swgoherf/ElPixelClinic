using Profiles.Application.DTOs.DoctorDtos;

namespace Profiles.Application.Common.Interfaces;

public interface IDoctorCacheService
{
    Task<IEnumerable<DoctorCardResponseDto>?> GetCardsAsync(DoctorFilterParameters filters, CancellationToken cancellationToken = default);
    Task SetCardsAsync(DoctorFilterParameters filters, IEnumerable<DoctorCardResponseDto> cards, TimeSpan? ttl = null, CancellationToken cancellationToken = default);
    Task InvalidateAllAsync(CancellationToken cancellationToken = default);
}
