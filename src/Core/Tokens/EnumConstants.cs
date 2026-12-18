using System.Collections.Generic;
using System.Linq;
using UELib.Flags;
using UELib.Tokens;

namespace UELib.Core
{
    public partial class UStruct
    {
        public partial class UByteCodeDecompiler
        {
            /// <summary>
            /// Prints the byte constant of an expression, if it is one, as a name of the enum.
            /// The compiler stores enum constants as plain bytes, e.g. Physics == 1 for Physics == PHYS_Walking.
            /// </summary>
            internal void NameConstant(Token? token, UEnum? enumType)
            {
                if (enumType == null)
                    return;

                if (token is PrimitiveCastToken { CastOpCode: CastToken.ByteToInt })
                    token = OperandOf(token);

                if (token is ByteConstToken constant)
                    constant.EnumType = enumType;
            }

            /// <summary>
            /// Names a byte constant in either of the next two expressions, e.g. of an assignment or a comparison,
            /// after the enum of the other.
            /// </summary>
            internal void NameConstantsOfOperands()
            {
                var left = PeekToken;
                var right = TokenAt((ushort)(left.Position + left.Size));
                NameConstant(right, GetEnum(left));
                NameConstant(left, GetEnum(right));
            }

            /// <summary>
            /// Hides the casts of the next two expressions if they compare an enum with another byte.
            /// Bytes have no comparison operators, so the compiler casts both to int by itself.
            /// </summary>
            internal void HideCastsOfEnumComparison()
            {
                var left = PeekToken;
                var right = TokenAt((ushort)(left.Position + left.Size));
                if (left is PrimitiveCastToken { CastOpCode: CastToken.ByteToInt } leftCast
                    && right is PrimitiveCastToken { CastOpCode: CastToken.ByteToInt } rightCast
                    && (GetEnum(left) ?? GetEnum(right)) != null
                    // The cast also serves as the parentheses of an operation.
                    && !FunctionToken.IsOperation(OperandOf(left)!)
                    && !FunctionToken.IsOperation(OperandOf(right)!))
                {
                    leftCast.IsImplicit = true;
                    rightCast.IsImplicit = true;
                }
            }

            /// <summary>
            /// Names the byte constants in the arguments of a call after the enums of its parameters.
            /// </summary>
            internal void NameConstantsOfArguments(FunctionToken call)
            {
                var function = GetFunction(call);
                if (function == null)
                    return;

                var parms = EnumerateLoadedFields(function)
                    .OfType<UProperty>()
                    .Where(property => property.IsParm() && !property.PropertyFlags.HasFlag(PropertyFlag.ReturnParm));
                var argument = PeekToken;
                foreach (var parm in parms)
                {
                    if (argument == null || argument is EndFunctionParmsToken)
                        break;

                    NameConstant(argument, GetEnum(parm));
                    argument = TokenAt((ushort)(argument.Position + argument.Size));
                }
            }

            /// <summary>
            /// Names the byte constant of a returned expression after the enum of the function's return value.
            /// </summary>
            internal void NameConstantOfReturn(Token expression)
            {
                if (_Container is UFunction function)
                    NameConstant(expression, GetEnum(GetReturnProperty(function)));
            }

            /// <summary>
            /// Names the byte constants of the cases of a switch after the enum of its expression.
            /// </summary>
            internal void NameConstantsOfCases(Token switchToken, UField? expressionField)
            {
                var enumType = GetEnum(Resolve(expressionField as UProperty)) ?? GetEnum(OperandOf(switchToken));
                if (enumType == null)
                    return;

                var caseToken = TokenAt((ushort)(switchToken.Position + switchToken.Size)) as CaseToken;
                // Each case jumps to the next one.
                while (caseToken is { IsDefault: false } && caseToken.CodeOffset > caseToken.Position)
                {
                    NameConstant(OperandOf(caseToken), enumType);
                    caseToken = TokenAt(caseToken.CodeOffset) as CaseToken;
                }
            }

            /// <summary>
            /// The enum of the value of an expression, such as a variable, struct member, array element or call.
            /// </summary>
            private UEnum? GetEnum(Token? token)
            {
                if (token is PrimitiveCastToken { CastOpCode: CastToken.ByteToInt })
                    return GetEnum(OperandOf(token));

                return GetEnum(GetProperty(token));
            }

            private static UEnum? GetEnum(UProperty? property)
            {
                var enumType = Resolve((property as UByteProperty)?.Enum);
                return enumType?.Names != null ? enumType : null;
            }

            private UProperty? GetProperty(Token? token)
            {
                var property = token switch
                {
                    FieldToken field => field.Object as UProperty,
                    ContextToken context => context.Property as UProperty,
                    StructMemberToken member => member.Property as UProperty,
                    ArrayElementToken element => GetElementProperty(element),
                    FunctionToken call => GetReturnProperty(GetFunction(call)),
                    _ => null
                };
                return Resolve(property);
            }

            private UProperty? GetElementProperty(ArrayElementToken element)
            {
                var key = OperandOf(element);
                if (key == null)
                    return null;

                var array = GetProperty(TokenAt((ushort)(key.Position + key.Size)));
                return array is UArrayProperty dynamicArray ? Resolve(dynamicArray.InnerProperty) : array;
            }

            private static UProperty? GetReturnProperty(UFunction? function)
            {
                return function == null
                    ? null
                    : EnumerateLoadedFields(function)
                        .OfType<UProperty>()
                        .FirstOrDefault(property => property.PropertyFlags.HasFlag(PropertyFlag.ReturnParm));
            }

            private UFunction? GetFunction(FunctionToken call)
            {
                switch (call)
                {
                    case FinalFunctionToken final:
                        return Resolve(final.Function);

                    case NativeFunctionToken native:
                        return Resolve(native.NativeItem?.Function);

                    case VirtualFunctionToken virtualCall:
                        return FindFunction(GetCalleeClass(call), virtualCall.FunctionName);

                    case GlobalFunctionToken globalCall:
                        return FindFunction(GetCalleeClass(call), globalCall.FunctionName);

                    default:
                        return null;
                }
            }

            /// <summary>
            /// The class of the object that a call is made on: the context's, or the class of the decompiled function.
            /// </summary>
            private UClass? GetCalleeClass(Token call)
            {
                // A member ends where its context does.
                var context = DeserializedTokens
                    .OfType<ContextToken>()
                    .LastOrDefault(token => token.Position < call.Position
                                            && token.Position + token.Size == call.Position + call.Size);
                if (context == null)
                {
                    UObject? outer = _Container;
                    while (outer != null && !(outer is UClass))
                        outer = outer.Outer;

                    return (UClass?)outer;
                }

                var expression = OperandOf(context);
                var contextClass = expression switch
                {
                    ObjectConstToken { ObjectRef: UClass staticClass } when context is ClassContextToken => staticClass,
                    _ => (GetProperty(expression) as UObjectProperty)?.Object as UClass
                };
                return Resolve(contextClass);
            }

            private static UFunction? FindFunction(UClass? uClass, UName name)
            {
                var function = uClass?
                    .EnumerateResolvedSupers()
                    .SelectMany(EnumerateLoadedFields)
                    .OfType<UFunction>()
                    .FirstOrDefault(field => IsNamed(field, name));
                return Resolve(function);
            }

            internal static bool IsOverridable(UFunction function)
            {
                return Resolve(function) is { } declaration && !declaration.FunctionFlags.HasFlag(FunctionFlag.Final);
            }

            private Token? OperandOf(Token token)
            {
                int index = DeserializedTokens.IndexOf(token);
                return index != -1 && index + 1 < DeserializedTokens.Count ? DeserializedTokens[index + 1] : null;
            }

            /// <summary>
            /// Enumerates the fields of a struct, loading each, because a field links to the next one only once it is loaded.
            /// </summary>
            private static IEnumerable<UField> EnumerateLoadedFields(UStruct uStruct)
            {
                for (var field = uStruct.Children; field != null; field = field.NextField)
                {
                    EnsureLoaded(field);
                    yield return field;
                }
            }

            /// <summary>
            /// Returns the loaded declaration of a field, following imports into <see cref="UnrealPackage.ExternalStructs"/>.
            /// </summary>
            private static T? Resolve<T>(T? field)
                where T : UField
            {
                if (field?.ImportTable != null)
                {
                    if (field is UStruct uStruct && uStruct.ResolveImport() is T declaration && declaration != field)
                        return declaration;

                    var outer = field.Outer is UStruct outerStruct ? Resolve(outerStruct) : null;
                    field = outer?.ExportTable != null
                        ? EnumerateLoadedFields(outer).OfType<T>().FirstOrDefault(f => IsNamed(f, field.Name))
                        : null;
                }

                if (field != null)
                    EnsureLoaded(field);

                return field;
            }

            // UName compares indexes into the name table of its own package.
            private static bool IsNamed(UObject uObject, UName name)
            {
                return string.Equals(uObject.Name.ToString(), name.ToString(), System.StringComparison.OrdinalIgnoreCase);
            }

            private static void EnsureLoaded(UObject uObject)
            {
                if (uObject.ExportTable != null
                    && !uObject.DeserializationState.HasFlag(UObject.ObjectState.Deserialized)
                    && !uObject.DeserializationState.HasFlag(UObject.ObjectState.Errorlized))
                {
                    uObject.Load();
                }
            }
        }
    }
}
