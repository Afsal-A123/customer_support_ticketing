using FluentAssertions;
using HelpDesk360.Application.Validators;
using HelpDesk360.Contracts.Auth;

namespace HelpDesk360.UnitTests.Auth;

public sealed class AuthValidatorsTests
{
    private readonly RegisterCustomerRequestValidator _registerValidator = new();
    private readonly LoginRequestValidator _loginValidator = new();

    [Fact]
    public void RegisterValidator_ShouldPass_WhenRequestIsValid()
    {
        var request = new RegisterCustomerRequest(
            "alex@acme.com",
            "StrongPass123",
            "Alex Rivera",
            "Acme Corp",
            "+1-555-0100");

        var result = _registerValidator.Validate(request);

        result.IsValid.Should().BeTrue();
    }

    [Theory]
    [InlineData("not-an-email", "StrongPass123", "Alex Rivera")]
    [InlineData("alex@acme.com", "weak", "Alex Rivera")]
    [InlineData("alex@acme.com", "lowercase123", "Alex Rivera")]
    [InlineData("alex@acme.com", "UPPERCASE123", "Alex Rivera")]
    [InlineData("alex@acme.com", "NoDigitsHere", "Alex Rivera")]
    [InlineData("alex@acme.com", "StrongPass123", "A")]
    public void RegisterValidator_ShouldFail_WhenInputIsInvalid(
        string email,
        string password,
        string displayName)
    {
        var request = new RegisterCustomerRequest(email, password, displayName, null, null);

        var result = _registerValidator.Validate(request);

        result.IsValid.Should().BeFalse();
    }

    [Fact]
    public void LoginValidator_ShouldFail_WhenEmailOrPasswordIsEmpty()
    {
        var result = _loginValidator.Validate(new LoginRequest("", ""));

        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(e => e.PropertyName == nameof(LoginRequest.Email));
        result.Errors.Should().Contain(e => e.PropertyName == nameof(LoginRequest.Password));
    }
}
