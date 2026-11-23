using MassTransit;
using Microsoft.Extensions.Logging;
using ElPixelClinic.Contracts.Events;
using Profiles.Application.Common.Interfaces;
using Profiles.Domain.Entities;

namespace Profiles.Infrastructure.Consumers;

public class OfficeEventsConsumer :
    IConsumer<OfficeCreatedOrUpdatedEvent>,
    IConsumer<OfficeStatusChangedEvent>,
    IConsumer<OfficeDeletedEvent>
{
    private readonly IOfficeReplicaRepository _officeRepository;
    private readonly IDoctorCacheService _cacheService;
    private readonly ILogger<OfficeEventsConsumer> _logger;

    public OfficeEventsConsumer(
        IOfficeReplicaRepository officeRepository,
        IDoctorCacheService cacheService,
        ILogger<OfficeEventsConsumer> logger)
    {
        _officeRepository = officeRepository;
        _cacheService = cacheService;
        _logger = logger;
    }

    public async Task Consume(ConsumeContext<OfficeCreatedOrUpdatedEvent> context)
    {
        var msg = context.Message;

        _logger.LogInformation("Processing OfficeCreatedOrUpdatedEvent for Office ID: {OfficeId}, Address: {Address}", msg.Id, msg.Address);

        await _officeRepository.UpsertAsync(new OfficeReplicaEntity
        {
            Id = msg.Id,
            Address = msg.Address,
            IsActive = msg.IsActive
        });

        await _cacheService.InvalidateAllAsync();
    }

    public async Task Consume(ConsumeContext<OfficeStatusChangedEvent> context)
    {
        var msg = context.Message;

        _logger.LogInformation("Processing OfficeStatusChangedEvent for Office ID: {OfficeId}, IsActive: {IsActive}", msg.OfficeId, msg.IsActive);

        await _officeRepository.UpdateStatusAsync(msg.OfficeId, msg.IsActive);

        await _cacheService.InvalidateAllAsync();
    }

    public async Task Consume(ConsumeContext<OfficeDeletedEvent> context)
    {
        var msg = context.Message;

        _logger.LogInformation("Processing OfficeDeletedEvent for Office ID: {OfficeId}", msg.Id);

        await _officeRepository.DeleteAsync(msg.Id);

        await _cacheService.InvalidateAllAsync();
    }
}
