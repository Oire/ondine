using System.Runtime.InteropServices;

namespace Oire.Ondine.Tests.Ui;

/// <summary><c>PROPERTYKEY</c> (<c>wtypes.h</c>): which property of a shortcut.</summary>
/// <param name="Format">The group of properties.</param>
/// <param name="Id">The property in it.</param>
[StructLayout(LayoutKind.Sequential)]
internal readonly record struct PropertyKey(Guid Format, uint Id);
