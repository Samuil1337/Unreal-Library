using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Text;
using UELib.Branch;
using UELib.ObjectModel.Annotations;
using UELib.Tokens;

namespace UELib.Core
{
    public partial class UStruct
    {
        public partial class UByteCodeDecompiler
        {
            [ExprToken(ExprToken.EndFunctionParms)]
            public class EndFunctionParmsToken : Token
            {
            }

            public abstract class FunctionToken : Token
            {
                [MethodImpl(MethodImplOptions.AggressiveInlining)]
                protected UName DeserializeFunctionName(IUnrealStream stream)
                {
                    return ReadName(stream);
                }

                protected virtual void DeserializeCall(IUnrealStream stream)
                {
                    DeserializeParms();
                    Decompiler.DeserializeDebugToken();
                }

                [MethodImpl(MethodImplOptions.AggressiveInlining)]
                private void DeserializeParms()
                {
#pragma warning disable 642
                    while (!(DeserializeNext() is EndFunctionParmsToken)) ;
#pragma warning restore 642
                }

                /// <summary>
                /// Whether the token is an operator, as opposed to an ordinary function call.
                /// </summary>
                internal static bool IsOperation(Token t)
                {
                    return t is NativeFunctionToken { NativeItem.Type: not FunctionType.Function }
                        || t is FinalFunctionToken { Declaration: var function } && function.IsOperator()
                        || t is ComparisonToken
                        || t is DelegateComparisonToken;
                }

                private static (string? Name, byte Precedence) GetInfixOperator(Token t)
                {
                    // The right operand of && and || is wrapped so that it can be skipped.
                    if (t is SkipToken or PrimitiveCastToken { IsImplicit: true })
                    {
                        t = t.Decompiler.PeekToken;
                    }

                    switch (t)
                    {
                        case NativeFunctionToken token when token.NativeItem.Type == FunctionType.Operator:
                            return (token.NativeItem.Name, token.NativeItem.OperPrecedence);

                        case FinalFunctionToken { Declaration: var function } when function.IsOperator()
                                                                                    && !function.IsPre()
                                                                                    && !function.IsPost():
                            return (function.FriendlyName, function.OperPrecedence);

                        // The compiler parses these with the precedence of the == and != operators in Object.uc
                        case StructCmpEqToken _:
                        case DelegateCmpEqToken _:
                        case DelegateFunctionCmpEqToken _:
                            return ("==", 24);

                        case StructCmpNeToken _:
                        case DelegateCmpNeToken _:
                        case DelegateFunctionCmpNeToken _:
                            return ("!=", 26);

                        default:
                            return (null, 0);
                    }
                }

                private static string DecompileOperand(Token t, string parent, byte parentPrecedence, bool isRight)
                {
                    var (child, childPrecedence) = GetInfixOperator(t);
                    if (child == null)
                        return t.Decompile();

                    // Operators of the same precedence are evaluated from left to right.
                    bool isNeeded = isRight
                        ? childPrecedence >= parentPrecedence
                        : childPrecedence > parentPrecedence;
                    return isNeeded || IsClearerInParentheses(child, parent)
                        ? $"({t.Decompile()})"
                        : t.Decompile();
                }

                /// <summary>
                /// Whether readers who know the operator precedence of C would misread a nested operation without parentheses,
                /// e.g. A Dot B * C, where Dot and * have the same precedence.
                /// </summary>
                private static bool IsClearerInParentheses(string child, string parent)
                {
                    if (parent == "||" && child == "&&")
                        return true;

                    if (parent is "+=" or "-=" or "*=" or "/=" or "$=" or "@=")
                        return false;

                    bool IsConcatenation(string name) => name is "$" or "@";
                    bool IsUncommon(string name) => IsConcatenation(name) || char.IsLetter(name[0]);
                    return !(IsConcatenation(child) && IsConcatenation(parent))
                           && (IsUncommon(child) || IsUncommon(parent));
                }

                // The compiler doesn't accept any operator in the operand of a prefix operator, not even another prefix operator.
                private static string DecompileUnaryOperand(Token t)
                {
                    return IsOperation(t)
                        ? $"({t.Decompile()})"
                        : t.Decompile();
                }

                [MethodImpl(MethodImplOptions.AggressiveInlining)]
                private bool NeedsSpace(string operatorName)
                {
                    return char.IsUpper(operatorName[0])
                           || char.IsLower(operatorName[0]);
                }

                protected string DecompilePreOperator(string operatorName)
                {
                    var operandToken = NextToken();
                    string operand = DecompileUnaryOperand(operandToken);
                    AssertSkipCurrentToken<EndFunctionParmsToken>();

                    // Otherwise a negated negative number is read as a decrement.
                    if (operand.StartsWith(operatorName, StringComparison.Ordinal))
                    {
                        operand = $"({operand})";
                    }

                    // Only space out if we have a non-symbol operator name.
                    return NeedsSpace(operatorName)
                        ? $"{operatorName} {operand}"
                        : $"{operatorName}{operand}";
                }

                protected string DecompileOperator(string operatorName, byte operPrecedence = byte.MaxValue)
                {
                    if (operatorName is "==" or "!=" or "<" or ">" or "<=" or ">=")
                        Decompiler.NameConstantsOfOperands();

                    Decompiler.HideCastsOfOperands(operatorName);

                    string left = DecompileOperand(NextToken(), operatorName, operPrecedence, false);
                    string right = DecompileOperand(NextToken(), operatorName, operPrecedence, true);
                    // a - -b reads like a typo.
                    if (operatorName is "+" or "-" && right.StartsWith("-", StringComparison.Ordinal))
                    {
                        right = $"({right})";
                    }

                    AssertSkipCurrentToken<EndFunctionParmsToken>();
                    return $"{left} {operatorName} {right}";
                }

                protected string DecompilePostOperator(string operatorName)
                {
                    var operandToken = NextToken();
                    string operand = DecompileUnaryOperand(operandToken);
                    AssertSkipCurrentToken<EndFunctionParmsToken>();

                    // Only space out if we have a non-symbol operator name.
                    return NeedsSpace(operatorName)
                        ? $"{operand} {operatorName}"
                        : $"{operand}{operatorName}";
                }

                protected string DecompileCall(string functionName)
                {
                    if (Decompiler._IsWithinClassContext)
                    {
                        functionName = $"static.{functionName}";

                        // Set false elsewhere as well but to be sure we set it to false here to avoid getting static calls inside the params.
                        // e.g.
                        // A1233343.DrawText(Class'BTClient_Interaction'.static.A1233332(static.Max(0, A1233328 - A1233322[A1233222].StartTime)), true);
                        Decompiler._IsWithinClassContext = false;
                    }

                    string arguments = DecompileParms();
                    var output = $"{functionName}({arguments})";
                    return output;
                }

                private string DecompileParms()
                {
                    Decompiler.FormatArguments(this);
                    var tokens = new List<Tuple<Token, string>>();
                    {
                    next:
                        var t = NextToken();
                        HideWideningCast(t);
                        tokens.Add(Tuple.Create(t, t.Decompile()));
                        if (!(t is EndFunctionParmsToken))
                            goto next;
                    }

                    var output = new StringBuilder();
                    var hasPassedValue = false;
                    for (var i = 0; i < tokens.Count; ++i)
                    {
                        var t = tokens[i].Item1; // Token
                        string v = tokens[i].Item2; // Value

                        switch (t)
                        {
                            // Skipped optional parameters
                            case EmptyParmToken _:
                                output.Append(v);
                                break;

                            // End ")"
                            case EndFunctionParmsToken _:
                                output = new StringBuilder(output.ToString().TrimEnd(','));
                                break;

                            // Any passed values
                            default:
                                {
                                    if (i != tokens.Count - 1 && i > 0) // Skipped optional parameters
                                    {
                                        // Each skipped parameter has already been followed by its own comma.
                                        string separator = hasPassedValue ? "," : string.Empty;
                                        output.Append(v == string.Empty ? separator : $"{separator} ");
                                    }

                                    output.Append(v);
                                    hasPassedValue = true;
                                    break;
                                }
                        }
                    }

                    return output.ToString();
                }
            }

            [ExprToken(ExprToken.FinalFunction)]
            public class FinalFunctionToken : FunctionToken
            {
                public UFunction Function;

                /// <summary>
                /// Whether the function is called on another object, or a class.
                /// </summary>
                internal bool HasContext;

                /// <summary>
                /// The loaded declaration of the function, because an import has no flags to tell whether it is an operator.
                /// </summary>
                internal UFunction Declaration => Resolve(Function) ?? Function;

                public override void Deserialize(IUnrealStream stream)
                {
                    Function = stream.ReadObject<UFunction>();
                    Decompiler.AlignObjectSize();

                    DeserializeCall(stream);
                }

                public override string Decompile()
                {
                    var output = string.Empty;
                    var declaration = Declaration;
                    // Support for non native operators.
                    if (declaration.IsPost())
                    {
                        output = DecompilePostOperator(declaration.FriendlyName);
                    }
                    else if (declaration.IsPre())
                    {
                        output = DecompilePreOperator(declaration.FriendlyName);
                    }
                    else if (declaration.IsOperator())
                    {
                        output = DecompileOperator(declaration.FriendlyName, declaration.OperPrecedence);
                    }
                    else
                    {
                        if (IsSuperCall())
                        {
                            var scope = Decompiler._Container as UState ?? (UField)Decompiler._Container.Outer;
                            output = scope.Super != null && Function.Outer.Name == scope.Super.Name
                                ? "super."
                                : $"super({Function.Outer.Name}).";
                        }

                        output += DecompileCall(Function.Name);
                    }

                    Decompiler._CanAddSemicolon = true;
                    return output;
                }

                /// <summary>
                /// Whether the function is called through super.
                /// The compiler binds a call to a function if it is final or called through super, which is only allowed on self.
                /// </summary>
                private bool IsSuperCall()
                {
                    // A function that is bound to itself is final and recursive.
                    if (HasContext || Function == Decompiler._Container)
                        return false;

                    // A final function can't be overridden, so a function of the same name isn't final.
                    return Function.Name == Decompiler._Container.Name
                           || IsOverridable(Function);
                }
            }

            [ExprToken(ExprToken.VirtualFunction)]
            public class VirtualFunctionToken : FunctionToken
            {
                public UName FunctionName;

                public override void Deserialize(IUnrealStream stream)
                {
                    // FIXME: Version, seen in EndWar (222) and R6Vegas (v241), gone at least since RoboBlitz (369)
                    if (stream.Version >= (uint)PackageObjectLegacyVersion.UE3 &&
                        stream.Version <= 241)
                    {
                        byte isSuper = stream.ReadByte();
                        Decompiler.AlignSize(sizeof(byte));
                    }

                    FunctionName = DeserializeFunctionName(stream);
                    DeserializeCall(stream);
                }

                public override string Decompile()
                {
                    Decompiler._CanAddSemicolon = true;
                    return DecompileCall(FunctionName);
                }
            }

            [ExprToken(ExprToken.GlobalFunction)]
            public class GlobalFunctionToken : FunctionToken
            {
                public UName FunctionName;

                public override void Deserialize(IUnrealStream stream)
                {
                    FunctionName = DeserializeFunctionName(stream);
                    DeserializeCall(stream);
                }

                public override string Decompile()
                {
                    Decompiler._CanAddSemicolon = true;
                    return $"global.{DecompileCall(FunctionName)}";
                }
            }

            [ExprToken(ExprToken.DelegateFunction)]
            public class DelegateFunctionToken : FunctionToken
            {
                public byte? IsLocal;
                public UProperty DelegateProperty;
                public UName FunctionName;

                public override void Deserialize(IUnrealStream stream)
                {
                    // FIXME: Version
                    if (stream.Version >= (uint)PackageObjectLegacyVersion.IsLocalAddedToDelegateFunctionToken)
                    {
                        IsLocal = stream.ReadByte();
                        Decompiler.AlignSize(sizeof(byte));
                    }

                    DelegateProperty = stream.ReadObject<UProperty>();
                    Decompiler.AlignObjectSize();

                    FunctionName = DeserializeFunctionName(stream);
                    DeserializeCall(stream);
                }

                public override string Decompile()
                {
                    Decompiler._CanAddSemicolon = true;
                    return DecompileCall(FunctionName);
                }
            }

            [ExprToken(ExprToken.NativeFunction)]
            public class NativeFunctionToken : FunctionToken
            {
                public NativeTableItem NativeItem;

                public override void Deserialize(IUnrealStream stream)
                {
                    DeserializeCall(stream);
                }

                public override string Decompile()
                {
                    string output;
                    switch (NativeItem.Type)
                    {
                        case FunctionType.Function:
                            output = DecompileCall(NativeItem.Name);
                            break;

                        case FunctionType.Operator:
                            output = DecompileOperator(NativeItem.Name, NativeItem.OperPrecedence);
                            break;

                        case FunctionType.PostOperator:
                            output = DecompilePostOperator(NativeItem.Name);
                            break;

                        case FunctionType.PreOperator:
                            output = DecompilePreOperator(NativeItem.Name);
                            break;

                        default:
                            output = DecompileCall(NativeItem.Name);
                            break;
                    }

                    Decompiler._CanAddSemicolon = true;
                    return output;
                }
            }
        }
    }
}
