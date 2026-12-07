using System.Reflection;
using Avalonia.Controls;
using libQBAvalonia.Attributes;
using Microsoft.Extensions.DependencyInjection;

namespace QBDrumMap.Services;

/// <summary>
/// DI属性が付いた型を走査してサービスを登録する。
/// 属性の種別は型の厳密比較で判定し、不正な指定や属性による登録の競合は登録時に例外とする。
/// </summary>
public static class DIAttributeRegistrar
{
    /// <summary>
    /// 指定アセンブリ内のDI属性付き型を登録する。
    /// </summary>
    public static void Register(IServiceCollection services, Assembly assembly)
    {
        Register(services, assembly.GetTypes().Where(t => t.GetCustomAttribute<DIAttribute>() != null));
    }

    /// <summary>
    /// 指定した型の集合をDI属性に従って登録する。
    /// </summary>
    public static void Register(IServiceCollection services, IEnumerable<Type> targets)
    {
        // 属性による登録でサービス型が競合していないかを調べるための記録（サービス型 → 実装型と登録元）
        var registered = new Dictionary<Type, (Type Implementation, Type Owner)>();

        void Add(Type owner, Type service, Type implementation, bool singleton)
        {
            if (registered.TryGetValue(service, out var existing))
            {
                // 同じ実装型への同一登録（複数ViewModelによるView共有など）は競合としない
                if (existing.Implementation == implementation)
                {
                    return;
                }

                throw new InvalidOperationException(
                    $"DI属性の登録が競合しています。サービス型 {service.FullName} は {existing.Owner.FullName} により {existing.Implementation.FullName} として登録済みですが、" +
                    $"{owner.FullName} が {implementation.FullName} として登録しようとしました。");
            }

            registered.Add(service, (implementation, owner));

            if (singleton)
            {
                services.AddSingleton(service, implementation);
            }
            else
            {
                services.AddTransient(service, implementation);
            }
        }

        foreach (var t in targets)
        {
            var attr = t.GetCustomAttribute<DIAttribute>()
                ?? throw new InvalidOperationException($"{t.FullName} にDI属性が付いていません。");
            var attrType = attr.GetType();
            var definition = attrType.IsGenericType ? attrType.GetGenericTypeDefinition() : attrType;

            RequireConcrete(t, t, attrType, "属性を付けた型");

            if (definition == typeof(DIWindowAttribute<,>))
            {
                var contract = Require(attr.Type1, t, attrType, nameof(DIAttribute.Type1));
                var window = Require(attr.Type2, t, attrType, nameof(DIAttribute.Type2));
                RequireNotOpen(contract, t, attrType, nameof(DIAttribute.Type1));
                RequireConcrete(window, t, attrType, nameof(DIAttribute.Type2));
                RequireAssignable(contract, window, t, attrType);
                RequireBase(window, typeof(Window), t, attrType, nameof(DIAttribute.Type2));

                Add(t, t, t, false);
                Add(t, contract, window, false);
            }
            else if (definition == typeof(DIWindowAttribute<>))
            {
                var window = Require(attr.Type1, t, attrType, nameof(DIAttribute.Type1));
                RequireConcrete(window, t, attrType, nameof(DIAttribute.Type1));
                RequireBase(window, typeof(Window), t, attrType, nameof(DIAttribute.Type1));

                Add(t, t, t, false);
                Add(t, window, window, false);
            }
            else if (definition == typeof(DIPageAttribute<>))
            {
                var view = Require(attr.Type1, t, attrType, nameof(DIAttribute.Type1));
                RequireConcrete(view, t, attrType, nameof(DIAttribute.Type1));
                RequireBase(view, typeof(UserControl), t, attrType, nameof(DIAttribute.Type1));

                Add(t, t, t, false);
                Add(t, view, view, false);
                services.AddSingleton(new PageRegistration(t, view, ((DIPageAttribute)attr).CacheMode));
            }
            else if (definition == typeof(DIUserControlAttribute<>))
            {
                var view = Require(attr.Type1, t, attrType, nameof(DIAttribute.Type1));
                RequireConcrete(view, t, attrType, nameof(DIAttribute.Type1));
                RequireBase(view, typeof(UserControl), t, attrType, nameof(DIAttribute.Type1));

                Add(t, t, t, false);
                Add(t, view, view, false);
            }
            else if (definition == typeof(DISingletonAttribute<>))
            {
                var contract = Require(attr.Type1, t, attrType, nameof(DIAttribute.Type1));
                RequireNotOpen(contract, t, attrType, nameof(DIAttribute.Type1));
                RequireAssignable(contract, t, t, attrType);

                Add(t, contract, t, true);
            }
            else if (attrType == typeof(DISingletonAttribute))
            {
                Add(t, t, t, true);
            }
            else
            {
                throw new InvalidOperationException(
                    $"未対応のDI属性です。対象型: {t.FullName}、属性型: {attrType.FullName}");
            }
        }
    }

    private static Type Require(Type value, Type target, Type attrType, string name)
    {
        return value ?? throw new InvalidOperationException(
            $"DI属性に {name} が指定されていません。対象型: {target.FullName}、属性型: {attrType.FullName}");
    }

    private static void RequireConcrete(Type value, Type target, Type attrType, string name)
    {
        if (value.IsAbstract || value.IsInterface || value.ContainsGenericParameters)
        {
            throw new InvalidOperationException(
                $"DI属性には具象型を指定してください（{name}: {value.FullName}）。対象型: {target.FullName}、属性型: {attrType.FullName}");
        }
    }

    private static void RequireNotOpen(Type value, Type target, Type attrType, string name)
    {
        if (value.ContainsGenericParameters)
        {
            throw new InvalidOperationException(
                $"DI属性にオープンジェネリック型は指定できません（{name}: {value.FullName}）。対象型: {target.FullName}、属性型: {attrType.FullName}");
        }
    }

    private static void RequireAssignable(Type contract, Type implementation, Type target, Type attrType)
    {
        if (!contract.IsAssignableFrom(implementation))
        {
            throw new InvalidOperationException(
                $"{implementation.FullName} は {contract.FullName} に代入できません。対象型: {target.FullName}、属性型: {attrType.FullName}");
        }
    }

    private static void RequireBase(Type value, Type baseType, Type target, Type attrType, string name)
    {
        if (!baseType.IsAssignableFrom(value))
        {
            throw new InvalidOperationException(
                $"{name} は {baseType.Name} 派生型である必要があります（{value.FullName}）。対象型: {target.FullName}、属性型: {attrType.FullName}");
        }
    }
}
