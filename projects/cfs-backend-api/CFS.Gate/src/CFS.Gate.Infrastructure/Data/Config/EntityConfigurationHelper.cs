using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CFS.Gate.Infrastructure.Data.Config;
internal static class EntityConfigurationHelper{internal static void ApplySnakeCase<T>(EntityTypeBuilder<T> entity) where T:class{foreach(var property in entity.Metadata.GetProperties())property.SetColumnName(ToSnake(property.Name));}private static string ToSnake(string value)=>string.Concat(value.Select((character,index)=>char.IsUpper(character)&&index>0?"_"+char.ToLowerInvariant(character):char.ToLowerInvariant(character).ToString()));}
