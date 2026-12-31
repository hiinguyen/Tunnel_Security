using BackendV2.Gateway;

namespace BackendV2.Auth;

/// <summary>Môi trường thật không được chạy với bí mật trống, ngắn, hoặc giá trị mẫu của môi trường phát triển.</summary>
public static class StartupSecrets
{
    private const int MinMqttPasswordLength = 12;
    private const int MinJwtSecretLength = 32;
    private const string SampleJwtSecretPrefix = "REPLACE_WITH_";
    private const string SampleAdminPassword = "ChangeMe123!";

    public static void Validate(MqttOptions mqtt, CameraOptions camera, string? jwtSecret, string? bootstrapAdminPassword)
    {
        if (IsWeak(jwtSecret, MinJwtSecretLength) || jwtSecret!.StartsWith(SampleJwtSecretPrefix, StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                $"Jwt:Secret must be a random value of at least {MinJwtSecretLength} characters, not the sample value, outside Development");
        }

        if (bootstrapAdminPassword == SampleAdminPassword)
        {
            throw new InvalidOperationException("Auth:BootstrapAdminPassword must not be the sample value outside Development");
        }

        if (mqtt.DynamicSecurity.Enabled
            && (IsWeak(mqtt.Password, MinMqttPasswordLength) || IsWeak(mqtt.DynamicSecurity.ProvisioningPassword, MinMqttPasswordLength)))
        {
            throw new InvalidOperationException(
                "Mqtt:Password and Mqtt:DynamicSecurity:ProvisioningPassword must be set to strong (12+ chars, non-default) values outside Development");
        }

        if (!string.IsNullOrEmpty(camera.IngestKey) && IsWeak(camera.IngestKey, CameraOptions.MinKeyLength))
        {
            throw new InvalidOperationException(
                $"Camera:IngestKey must have at least {CameraOptions.MinKeyLength} characters and not be a development default outside Development");
        }
    }

    private static bool IsWeak(string? secret, int minLength) =>
        string.IsNullOrEmpty(secret) || secret.Length < minLength || secret.StartsWith("dev-", StringComparison.Ordinal);
}
