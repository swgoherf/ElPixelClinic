using FluentAssertions;
using Moq;
using Profiles.Application.Common.Exceptions;
using Profiles.Application.Common.Interfaces;
using Profiles.Application.DTOs.DoctorDtos;
using Profiles.Application.Services;
using Profiles.Domain.Entities;
using Profiles.Domain.Enums;

namespace Profiles.Api.Tests.Services;

public class DoctorServiceTests
{
    private readonly Mock<IDoctorRepository> _doctorRepositoryMock;
    private readonly Mock<IOfficeReplicaRepository> _officeRepositoryMock;
    private readonly Mock<ISpecializationServiceReplicaRepository> _specializationRepositoryMock;
    private readonly Mock<IRegisteredEmailReplicaRepository> _registeredEmailRepositoryMock;
    private readonly Mock<IProfileEventPublisher> _eventPublisherMock;
    private readonly Mock<ICurrentUserService> _currentUserServiceMock;
    private readonly Mock<IDoctorCacheService> _doctorCacheServiceMock;
    private readonly DoctorService _doctorService;

    public DoctorServiceTests()
    {
        _doctorRepositoryMock = new Mock<IDoctorRepository>();
        _officeRepositoryMock = new Mock<IOfficeReplicaRepository>();
        _specializationRepositoryMock = new Mock<ISpecializationServiceReplicaRepository>();
        _registeredEmailRepositoryMock = new Mock<IRegisteredEmailReplicaRepository>();
        _eventPublisherMock = new Mock<IProfileEventPublisher>();
        _currentUserServiceMock = new Mock<ICurrentUserService>();
        _doctorCacheServiceMock = new Mock<IDoctorCacheService>();

        _doctorService = new DoctorService(
            _doctorRepositoryMock.Object,
            _officeRepositoryMock.Object,
            _specializationRepositoryMock.Object,
            _registeredEmailRepositoryMock.Object,
            _eventPublisherMock.Object,
            _currentUserServiceMock.Object,
            _doctorCacheServiceMock.Object
        );
    }

    [Fact]
    public async Task GetCardsAsync_WhenCacheHit_ShouldReturnCachedDataWithoutDbCall()
    {
        // Arrange
        var filters = new DoctorFilterParameters("Ivanov", "Therapist", null, true);
        var cachedCards = new List<DoctorCardResponseDto>
        {
            new(Guid.NewGuid(), null, "Ivan", "Ivanov", null, "Ivanov Ivan", "Therapist", 10, Guid.NewGuid(), "Minsk, Lenina 1")
        };

        _doctorCacheServiceMock
            .Setup(c => c.GetCardsAsync(filters, It.IsAny<CancellationToken>()))
            .ReturnsAsync(cachedCards);

        // Act
        var result = await _doctorService.GetCardsAsync(filters);

        // Assert
        result.Should().BeEquivalentTo(cachedCards);
        _doctorRepositoryMock.Verify(r => r.GetAllAsync(It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<Guid?>(), It.IsAny<bool>()), Times.Never);
    }

    [Fact]
    public async Task GetCardsAsync_WhenCacheMiss_ShouldFetchFromDb_MapAddress_AndSaveToCache()
    {
        // Arrange
        var officeId = Guid.NewGuid();
        var filters = new DoctorFilterParameters(null, null, null, true);

        _doctorCacheServiceMock
            .Setup(c => c.GetCardsAsync(filters, It.IsAny<CancellationToken>()))
            .ReturnsAsync((IEnumerable<DoctorCardResponseDto>?)null);

        var doctorEntity = new DoctorEntity
        {
            Id = Guid.NewGuid(),
            FirstName = "Petr",
            LastName = "Petrov",
            Specialization = "Surgeon",
            OfficeId = officeId,
            CareerStartYear = 2015,
            Status = DoctorStatus.AtWork
        };

        _doctorRepositoryMock
            .Setup(r => r.GetAllAsync(null, null, null, true))
            .ReturnsAsync(new List<DoctorEntity> { doctorEntity });

        _officeRepositoryMock
            .Setup(r => r.GetAllAsync())
            .ReturnsAsync(new List<OfficeReplicaEntity>
            {
                new() { Id = officeId, Address = "Gomel, Sovetskaya 10", IsActive = true }
            });

        // Act
        var result = (await _doctorService.GetCardsAsync(filters)).ToList();

        // Assert
        result.Should().HaveCount(1);
        result[0].FullName.Should().Be("Petrov Petr");
        result[0].OfficeAddress.Should().Be("Gomel, Sovetskaya 10");

        _doctorCacheServiceMock.Verify(c => c.SetCardsAsync(filters, It.IsAny<IEnumerable<DoctorCardResponseDto>>(), It.IsAny<TimeSpan?>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task CreateAsync_WhenValidData_ShouldAddDoctor_PublishEvent_AndInvalidateCache()
    {
        // Arrange
        var officeId = Guid.NewGuid();
        _currentUserServiceMock.Setup(s => s.IsReceptionistOrAdmin).Returns(true);

        var dto = new CreateDoctorDto(
            PhotoUrl: null,
            FirstName: "Sergey",
            LastName: "Smirnov",
            MiddleName: "Alexandrovich",
            DateOfBirth: new DateOnly(1980, 5, 12),
            Email: "sergey.smirnov@clinic.ru",
            Specialization: "Cardiology",
            OfficeId: officeId,
            CareerStartYear: 2005,
            Status: DoctorStatus.AtWork
        );

        _officeRepositoryMock
            .Setup(r => r.GetByIdAsync(officeId))
            .ReturnsAsync(new OfficeReplicaEntity { Id = officeId, Address = "Brest, Masherova 1", IsActive = true });

        _specializationRepositoryMock
            .Setup(r => r.HasAnyAsync())
            .ReturnsAsync(false);

        _doctorRepositoryMock
            .Setup(r => r.EmailExistsAsync(dto.Email, null))
            .ReturnsAsync(false);

        _registeredEmailRepositoryMock
            .Setup(r => r.ExistsAsync(dto.Email))
            .ReturnsAsync(false);

        // Act
        var result = await _doctorService.CreateAsync(dto);

        // Assert
        result.Should().NotBeNull();
        result.FullName.Should().Be("Smirnov Sergey Alexandrovich");
        result.OfficeAddress.Should().Be("Brest, Masherova 1");

        _doctorRepositoryMock.Verify(r => r.AddAsync(It.IsAny<DoctorEntity>()), Times.Once);
        _eventPublisherMock.Verify(p => p.PublishDoctorProfileCreatedAsync(It.IsAny<Guid>(), dto.Email, dto.FirstName, dto.LastName), Times.Once);
        _doctorCacheServiceMock.Verify(c => c.InvalidateAllAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task CreateAsync_WhenUserIsNotReceptionistOrAdmin_ShouldThrowForbiddenException()
    {
        // Arrange
        _currentUserServiceMock.Setup(s => s.IsReceptionistOrAdmin).Returns(false);

        var dto = new CreateDoctorDto(
            PhotoUrl: null,
            FirstName: "Sergey",
            LastName: "Smirnov",
            MiddleName: null,
            DateOfBirth: new DateOnly(1980, 5, 12),
            Email: "sergey@clinic.ru",
            Specialization: "Cardiology",
            OfficeId: Guid.NewGuid(),
            CareerStartYear: 2005
        );

        // Act
        var act = () => _doctorService.CreateAsync(dto);

        // Assert
        await act.Should().ThrowAsync<ForbiddenException>()
            .WithMessage("Only receptionists or administrators can create doctor profiles.");
    }

    [Fact]
    public async Task CreateAsync_WhenCareerStartYearEarlierThan16YearsFromBirth_ShouldThrowValidationException()
    {
        // Arrange
        _currentUserServiceMock.Setup(s => s.IsReceptionistOrAdmin).Returns(true);

        var dto = new CreateDoctorDto(
            PhotoUrl: null,
            FirstName: "Young",
            LastName: "Doctor",
            MiddleName: null,
            DateOfBirth: new DateOnly(2000, 1, 1),
            Email: "young@clinic.ru",
            Specialization: "Cardiology",
            OfficeId: Guid.NewGuid(),
            CareerStartYear: 2010 // age 10 < 16!
        );

        // Act
        var act = () => _doctorService.CreateAsync(dto);

        // Assert
        await act.Should().ThrowAsync<ValidationException>()
            .WithMessage("Career start year cannot be earlier than 16 years from date of birth.");
    }

    [Fact]
    public async Task CreateAsync_WhenCareerStartYearIsInFuture_ShouldThrowValidationException()
    {
        // Arrange
        _currentUserServiceMock.Setup(s => s.IsReceptionistOrAdmin).Returns(true);

        var dto = new CreateDoctorDto(
            PhotoUrl: null,
            FirstName: "Future",
            LastName: "Doctor",
            MiddleName: null,
            DateOfBirth: new DateOnly(1980, 1, 1),
            Email: "future@clinic.ru",
            Specialization: "Cardiology",
            OfficeId: Guid.NewGuid(),
            CareerStartYear: DateTime.UtcNow.Year + 5
        );

        // Act
        var act = () => _doctorService.CreateAsync(dto);

        // Assert
        await act.Should().ThrowAsync<ValidationException>()
            .WithMessage("Career start year cannot be in the future.");
    }

    [Fact]
    public async Task CreateAsync_WhenEmailAlreadyExistsInIdentity_ShouldThrowConflictException()
    {
        // Arrange
        var officeId = Guid.NewGuid();
        _currentUserServiceMock.Setup(s => s.IsReceptionistOrAdmin).Returns(true);

        var dto = new CreateDoctorDto(
            PhotoUrl: null,
            FirstName: "Anna",
            LastName: "Smirnova",
            MiddleName: null,
            DateOfBirth: new DateOnly(1985, 1, 1),
            Email: "existing@clinic.ru",
            Specialization: "Pediatrics",
            OfficeId: officeId,
            CareerStartYear: 2012
        );

        _officeRepositoryMock
            .Setup(r => r.GetByIdAsync(officeId))
            .ReturnsAsync(new OfficeReplicaEntity { Id = officeId, Address = "Minsk", IsActive = true });

        _registeredEmailRepositoryMock
            .Setup(r => r.ExistsAsync(dto.Email))
            .ReturnsAsync(true);

        // Act
        var act = () => _doctorService.CreateAsync(dto);

        // Assert
        await act.Should().ThrowAsync<ConflictException>()
            .WithMessage("User with this email already exists.");
    }

    [Fact]
    public async Task ChangeStatusAsync_WhenReceptionist_ShouldUpdateStatusAndInvalidateCache()
    {
        // Arrange
        var doctorId = Guid.NewGuid();
        _currentUserServiceMock.Setup(s => s.IsReceptionistOrAdmin).Returns(true);

        _doctorRepositoryMock
            .Setup(r => r.GetByIdAsync(doctorId))
            .ReturnsAsync(new DoctorEntity { Id = doctorId, Status = DoctorStatus.AtWork });

        // Act
        await _doctorService.ChangeStatusAsync(doctorId, DoctorStatus.OnVacation);

        // Assert
        _doctorRepositoryMock.Verify(r => r.UpdateStatusAsync(doctorId, DoctorStatus.OnVacation), Times.Once);
        _doctorCacheServiceMock.Verify(c => c.InvalidateAllAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task ChangeStatusAsync_WhenDoctorNotFound_ShouldThrowNotFoundException()
    {
        // Arrange
        var doctorId = Guid.NewGuid();
        _currentUserServiceMock.Setup(s => s.IsReceptionistOrAdmin).Returns(true);

        _doctorRepositoryMock
            .Setup(r => r.GetByIdAsync(doctorId))
            .ReturnsAsync((DoctorEntity?)null);

        // Act
        var act = () => _doctorService.ChangeStatusAsync(doctorId, DoctorStatus.SickLeave);

        // Assert
        await act.Should().ThrowAsync<NotFoundException>()
            .WithMessage($"Doctor with ID '{doctorId}' was not found.");
    }
}
