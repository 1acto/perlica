using Microsoft.UI.Xaml.Data;

namespace Perlica.App;

/// <summary>Lets x:Bind TwoWay hand a selector's object back to a typed property.</summary>
public sealed partial class PassThroughConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, string language) => value;
    public object? ConvertBack(object? value, Type targetType, object? parameter, string language) => value;
}
