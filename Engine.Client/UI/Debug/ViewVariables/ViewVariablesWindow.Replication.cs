using System;
using System.Linq;
using System.Reflection;
using Engine.Shared.Debug.ViewVariables;
using Engine.Shared.GameObjects;
using Engine.Shared.GameObjects.Factories;
using Engine.Shared.IoC;
using Microsoft.Xna.Framework;

namespace Engine.Client.UI.Debug.ViewVariables;

public sealed partial class ViewVariablesWindow
{
    private static readonly Color ReplicatedText = new(150, 200, 255);

    private static Label? AddReplicationLabel(VVPath path)
    {
        if (path.Steps.Count != 0 || GetNetworkedComponent(path) is null)
            return null;

        return new Label
        {
            Text = Loc.GetString("engine-vv-replicated-comp"),
            Color = ReplicatedText,
            TextVerticalAlign = VerticalAlignment.Center,
        };
    }

    /// <summary>
    /// Whether <paramref name="member"/> is a [NetField] right on a networked component.
    /// </summary>
    private static bool IsNetField(VVMemberInfo member)
    {
        var path = member.Path;
        if (path.Steps.Count != 1 || path.Steps[0] is not MemberStep step || GetNetworkedComponent(path) is not { } type)
            return false;

        return type.GetMember(step.Name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
            .Any(m => m.GetCustomAttribute<NetFieldAttribute>() is not null);
    }

    // the component a path starts at, when it is one that goes over the network
    private static Type? GetNetworkedComponent(VVPath path)
    {
        if (path.Root.Kind != VVRootKind.Component || path.Root.ComponentTypeName is not { } name)
            return null;

        var compFac = IoCManager.Resolve<ComponentFactory>();
        return compFac.GetTypeByString(name) is { } type && compFac.IsNetworked(type) ? type : null;
    }
}
