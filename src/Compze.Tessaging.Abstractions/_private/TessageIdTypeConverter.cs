using System.ComponentModel;
using System.Globalization;

namespace Compze.Tessaging._private;

sealed class TessageIdTypeConverter : TypeConverter
{
   public override bool CanConvertFrom(ITypeDescriptorContext? context, Type sourceType) => sourceType == typeof(string) || base.CanConvertFrom(context, sourceType);

   public override object? ConvertFrom(ITypeDescriptorContext? context, CultureInfo? culture, object value) =>
      value is string text ? new TessageId(Guid.Parse(text)) : base.ConvertFrom(context, culture, value);

   public override bool CanConvertTo(ITypeDescriptorContext? context, Type? destinationType) => destinationType == typeof(string) || base.CanConvertTo(context, destinationType);

   public override object? ConvertTo(ITypeDescriptorContext? context, CultureInfo? culture, object? value, Type destinationType) =>
      destinationType == typeof(string) && value is TessageId id ? id.Value.ToString() : base.ConvertTo(context, culture, value, destinationType);
}
