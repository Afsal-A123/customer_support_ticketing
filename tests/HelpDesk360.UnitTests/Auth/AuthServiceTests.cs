using FluentAssertions;
using HelpDesk360.Application.Abstractions;
using HelpDesk360.Application.Exceptions;
using HelpDesk360.Application.Features.Auth;
using HelpDesk360.Application.Validators;
using HelpDesk360.Contracts.Auth;
using HelpDesk360.Contracts.Common;
using NSubstitute;

namespace HelpDesk360.UnitTests.Auth;

public sealed class AuthServiceTests
{
    private readonly IIdentityAuthService _identityAuthService = Substitute.For<IIdentityAuthService>();
    private readonly AuthService _sut;

    public AuthServiceTests()
    {
        _sut = new AuthService(
            new RegisterCustomerRequestValidator(),
            new LoginRequestValidator(),
            _identityAuthService);
    }

    [Fact]
    public async Task RegisterCustomerAsync_ShouldThrowValidationException_AndSkipIdentityService_WhenInvalid()
    {
        var request = new RegisterCustomerRequest("invalid", "short", "A", null, null);

        var act = () => _sut.RegisterCustomerAsync(request, CancellationToken.None);

        await act.Should().ThrowAsync<ValidationAppException>();
        await _identityAuthService.DidNotReceiveWithAnyArgs()
            .RegisterCustomerAsync(default!, default);
    }

    [Fact]
    public async Task LoginAsync_ShouldForwardToIdentityService_WhenRequestIsValid()
    {
        var request = new LoginRequest("customer@acme.com", "ValidPass1");
        var expected = new AuthResponse(
            "jwt-token",
            DateTimeOffset.UtcNow.AddMinutes(30),
            new UserProfileDto(
                Guid.NewGuid(),
                request.Email,
                "Customer",
                [RoleNames.Customer],
                Guid.NewGuid(),
                null,
                null));

        _identityAuthService.LoginAsync(request, Arg.Any<CancellationToken>())
            .Returns(expected);

        var result = await _sut.LoginAsync(request, CancellationToken.None);

        result.Should().BeSameAs(expected);
        await _identityAuthService.Received(1).LoginAsync(request, Arg.Any<CancellationToken>());
    }
}
