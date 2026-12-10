using FluentAssertions;
using Moq;
using Profiles.Application.Common.Exceptions;
using Profiles.Application.Common.Interfaces;
using Profiles.Application.DTOs.ReceptionistDtos;
using Profiles.Application.Services;
using Profiles.Domain.Entities;

namespace Profiles.Api.Tests.Services;

public class ReceptionistServiceTests
{
    private readonly Mock<IReceptionistRepository> _receptionistRepositoryMock;
    private readonly Mock<IOfficeReplicaRepository> _officeRepositoryMock;
    private readonly Mock<IRegisteredEmailReplicaRepository> _registeredEmailRepositoryMock;
    private readonly Mock<IProfileEventPublisher> _eventPublisherMock;
    private readonly Mock<ICurrentUserService> _currentUserServiceMock;
    private readonly ReceptionistService _receptionistService;

    public ReceptionistServiceTests()
    {
        _receptionistRepositoryMock = new Mock<IReceptionistRepository>();
        _officeRepositoryMock = new Mock<IOfficeReplicaRepository>();
        _registeredEmailRepositoryMock = new Mock<IRegisteredEmailReplicaRepository>();
        _eventPublisherMock = new Mock<IProfileEventPublisher>();
        _currentUserServiceMock = new Mock<ICurrentUserService>();

        _receptionistService = new ReceptionistService(
            _receptionistRepositoryMock.Object,
            _officeRepositoryMock.Object,
            _registeredEmailRepositoryMock.Object,
            _eventPublisherMock.Object,
            _currentUserServiceMock.Object
        );
    }

    [Fact]
    public async Task CreateAsync_WhenValidData_ShouldCreateReceptionistAndPublishEvent()
    {
        // Arrange
        var officeId = Guid.NewGuid();
        _currentUserServiceMock.Setup(s => s.IsReceptionistOrAdmin).Returns(true);

        var dto = new CreateReceptionistDto(
            PhotoUrl: null,
            FirstName: "Olga",
            LastName: "Kozlova",
            MiddleName: "Petrovna",
            Email: "olga.kozlova@clinic.ru",
            OfficeId: officeId
        );

        _officeRepositoryMock
            .Setup(r => r.GetByIdAsync(officeId))
            .ReturnsAsync(new OfficeReplicaEntity { Id = officeId, Address = "Minsk, Nezavisimosti 50", IsActive = true });

        _receptionistRepositoryMock
            .Setup(r => r.EmailExistsAsync(dto.Email, null))
            .ReturnsAsync(false);

        _registeredEmailRepositoryMock
            .Setup(r => r.ExistsAsync(dto.Email))
            .ReturnsAsync(false);

        // Act
        var result = await _receptionistService.CreateAsync(dto);

        // Assert
        result.Should().NotBeNull();
        result.FullName.Should().Be("Kozlova Olga Petrovna");
        result.OfficeAddress.Should().Be("Minsk, Nezavisimosti 50");

        _receptionistRepositoryMock.Verify(r => r.AddAsync(It.IsAny<ReceptionistEntity>()), Times.Once);
        _eventPublisherMock.Verify(p => p.PublishReceptionistProfileCreatedAsync(It.IsAny<Guid>(), dto.Email, dto.FirstName, dto.LastName), Times.Once);
    }

    [Fact]
    public async Task CreateAsync_WhenNotReceptionistOrAdmin_ShouldThrowForbiddenException()
    {
        // Arrange
        _currentUserServiceMock.Setup(s => s.IsReceptionistOrAdmin).Returns(false);

        var dto = new CreateReceptionistDto(
            PhotoUrl: null,
            FirstName: "Olga",
            LastName: "Kozlova",
            MiddleName: null,
            Email: "olga@clinic.ru",
            OfficeId: Guid.NewGuid()
        );

        // Act
        var act = () => _receptionistService.CreateAsync(dto);

        // Assert
        await act.Should().ThrowAsync<ForbiddenException>()
            .WithMessage("Only receptionists or administrators can create receptionist profiles.");
    }

    [Fact]
    public async Task DeleteAsync_WhenReceptionistExists_ShouldDeleteAndPublishEvent()
    {
        // Arrange
        var id = Guid.NewGuid();
        _currentUserServiceMock.Setup(s => s.IsReceptionistOrAdmin).Returns(true);

        _receptionistRepositoryMock
            .Setup(r => r.GetByIdAsync(id))
            .ReturnsAsync(new ReceptionistEntity { Id = id });

        // Act
        await _receptionistService.DeleteAsync(id);

        // Assert
        _receptionistRepositoryMock.Verify(r => r.DeleteAsync(id), Times.Once);
        _eventPublisherMock.Verify(p => p.PublishReceptionistProfileDeletedAsync(id), Times.Once);
    }

    [Fact]
    public async Task DeleteAsync_WhenReceptionistNotFound_ShouldThrowNotFoundException()
    {
        // Arrange
        var id = Guid.NewGuid();
        _currentUserServiceMock.Setup(s => s.IsReceptionistOrAdmin).Returns(true);

        _receptionistRepositoryMock
            .Setup(r => r.GetByIdAsync(id))
            .ReturnsAsync((ReceptionistEntity?)null);

        // Act
        var act = () => _receptionistService.DeleteAsync(id);

        // Assert
        await act.Should().ThrowAsync<NotFoundException>()
            .WithMessage($"Receptionist with ID '{id}' was not found.");
    }
}
