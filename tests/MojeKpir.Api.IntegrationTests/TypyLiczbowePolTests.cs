using System.Reflection;
using Microsoft.Extensions.DependencyInjection;
using MojeKpir.Application.Abstractions.Actions;
using MojeKpir.Application.Abstractions.Metadata;
using MojeKpir.Application.PolaWlasne;
using MojeKpir.Testing;

namespace MojeKpir.Api.IntegrationTests;

/// <summary>
/// Formularz wysyła <c>decimal</c> i <c>money</c> jako tekst, a <c>integer</c> jako liczbę JSON; API przyjmuje tylko taki zapis, więc typ pola musi odpowiadać typowi właściwości.
/// </summary>
public sealed class TypyLiczbowePolTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Fact]
    public void Typ_liczbowy_pola_odpowiada_typowi_wlasciwosci()
    {
        using var scope = factory.Services.CreateScope();
        var bledy = new List<string>();
        var sprawdzone = 0;
        foreach (var typ in typeof(FieldTypes).Assembly.GetTypes()
            .Where(t => t is { IsClass: true, IsAbstract: false, ContainsGenericParameters: false } && !UzywaPolWlasnych(t)))
        {
            foreach (var zasob in typ.GetInterfaces().Where(i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IFieldMetadataProvider<>)).Select(i => i.GetGenericArguments()[0]))
            {
                var pola = (IEnumerable<FieldMetadata>)typeof(TypyLiczbowePolTests).GetMethod(nameof(Pola), BindingFlags.NonPublic | BindingFlags.Static)!
                    .MakeGenericMethod(zasob).Invoke(null, [ActivatorUtilities.CreateInstance(scope.ServiceProvider, typ)])!;
                foreach (var p in pola.Where(p => p.Type is FieldTypes.DecimalNumber or FieldTypes.WholeNumber))
                {
                    if (zasob.GetProperty(p.Name, BindingFlags.IgnoreCase | BindingFlags.Public | BindingFlags.Instance) is not { } w)
                    {
                        continue;
                    }

                    sprawdzone++;
                    var clr = Nullable.GetUnderlyingType(w.PropertyType) ?? w.PropertyType;
                    if (clr != (p.Type == FieldTypes.WholeNumber ? typeof(int) : typeof(decimal)))
                    {
                        bledy.Add($"{typ.Name}.{p.Name}: pole {p.Type}, właściwość {clr.Name}");
                    }
                }
            }
        }

        bledy.ShouldBeEmpty();
        sprawdzone.ShouldBeGreaterThan(20);
    }

    /// <summary>Pola własne powstają z definicji firmy, nie z właściwości klasy.</summary>
    private static bool UzywaPolWlasnych(Type typ) => typ.GetConstructors().SelectMany(c => c.GetParameters()).Any(p => p.ParameterType == typeof(ICustomFieldsService));

    private static List<FieldMetadata> Pola<T>(IFieldMetadataProvider<T> provider)
        where T : class =>
        [.. provider.GetFields(new FormMetadataContext<T>(null, new ActionContext(new HashSet<string>())))];
}
