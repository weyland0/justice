using Justice.Contracts;

namespace Justice.Web.Application.Scales;

public static class DemoScaleDefinition
{
    public static IReadOnlyList<AttributeDefinition> Attributes => [
        new("NOVELTY", "Новизна", [new("TYPICAL", "Типовая"), new("NEW", "Новая")]),
        new("QUALIFICATION", "Квалификация", [new("BASIC", "Базовая"), new("HIGH", "Повышенная")])
    ];
    public static IReadOnlyList<ScaleRule> Rules => [
        new(new() {
                {
                    "NOVELTY",
                    "TYPICAL"
                },
                {
                    "QUALIFICATION",
                    "BASIC"
                }
            }, 1m),
        new(new() {
                {
                    "NOVELTY",
                    "NEW"
                },
                {
                    "QUALIFICATION",
                    "BASIC"
                }
            }, 1.25m),
        new(new() {
                {
                    "NOVELTY",
                    "TYPICAL"
                },
                {
                    "QUALIFICATION",
                    "HIGH"
                }
            }, 1.5m),
        new(new() {
                {
                    "NOVELTY",
                    "NEW"
                },
                {
                    "QUALIFICATION",
                    "HIGH"
                }
            }, 1.75m)
    ];
}
