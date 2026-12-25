using System;

namespace Freprocom.TypedUnits;

/// <summary>
/// A unit of exact quantities, such as money or the size of an order. A number whose unit contains it may not be in
/// a <c>float</c>, <c>double</c>, <c>Half</c> or <c>NFloat</c>.
/// </summary>
[AttributeUsage(AttributeTargets.Class)]
public sealed class ExactAttribute : Attribute;
