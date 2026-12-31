using BackendV2.Auth;
using BackendV2.Gateway;

namespace BackendV2.Tests.Api;

public class StartupSecretsTests
{
    private const string Strong = "a-strong-secret-0123456789-0123456789";

    private static void Validate(
        string? jwt = Strong, string? admin = "Some-Admin-1!", string? mqtt = Strong, string? provisioning = Strong, string? camera = Strong,
        bool dynamicSecurity = true) =>
        StartupSecrets.Validate(
            new MqttOptions { Password = mqtt, DynamicSecurity = new() { Enabled = dynamicSecurity, ProvisioningPassword = provisioning } },
            new CameraOptions { IngestKey = camera }, jwt, admin);

    [Fact]
    public void Strong_values_pass_and_optional_ones_may_be_absent()
    {
        Validate();
        Validate(admin: null, camera: null, mqtt: null, provisioning: null, dynamicSecurity: false);
    }

    [Fact]
    public void Missing_short_or_sample_values_stop_the_startup()
    {
        Action[] invalid =
        [
            () => Validate(jwt: null), () => Validate(jwt: "short"), () => Validate(jwt: "REPLACE_WITH_A_LONG_RANDOM_SECRET_KEY_32+_CHARS"),
            () => Validate(admin: "ChangeMe123!"), () => Validate(mqtt: null), () => Validate(provisioning: "dev-provision-password"),
            () => Validate(camera: "dev-camera-ingest-key"), () => Validate(camera: "short")
        ];

        Assert.All(invalid, check => Assert.Throws<InvalidOperationException>(check));
    }
}
