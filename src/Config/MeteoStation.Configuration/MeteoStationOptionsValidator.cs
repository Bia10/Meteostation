using Microsoft.Extensions.Options;

namespace MeteoStation.Configuration;

public sealed class MeteoStationOptionsValidator : IValidateOptions<MeteoStationOptions>
{
    public ValidateOptionsResult Validate(string? name, MeteoStationOptions options)
    {
        var errors = OptionsValidation.Validate(options);
        if (errors.Length > 0)
        {
            return ValidateOptionsResult.Fail(errors);
        }
        return ValidateOptionsResult.Success;
    }
}
