using UELib.Tokens;

namespace UELib.Core
{
    public partial class UStruct
    {
        public partial class UByteCodeDecompiler
        {
            /// <summary>
            /// Hides the cast of an expression whose type is given, e.g. of an argument or an assigned value.
            /// Casts that lose precision are also implicit there, but remain visible.
            /// </summary>
            internal static void HideWideningCast(Token? token)
            {
                if (token is PrimitiveCastToken
                    {
                        CastOpCode: CastToken.ByteToInt or CastToken.ByteToFloat or CastToken.IntToFloat
                    } cast)
                {
                    cast.IsImplicit = true;
                }
            }

            /// <summary>
            /// Hides the cast to a string of an expression that is coerced to one.
            /// </summary>
            private static void HideCastToString(Token? token)
            {
                if (token is PrimitiveCastToken
                    {
                        CastOpCode: CastToken.ByteToString or CastToken.IntToString or CastToken.BoolToString
                            or CastToken.FloatToString or CastToken.ObjectToString or CastToken.NameToString
                            or CastToken.VectorToString or CastToken.RotatorToString
                            or CastToken.InterfaceToString or CastToken.DelegateToString
                    } cast)
                {
                    cast.IsImplicit = true;
                }
            }

            /// <summary>
            /// Hides the casts of the next two expressions, if the compiler picks the same operator without them.
            /// It prefers int operators for bytes and integers, and float operators if either operand is a float.
            /// </summary>
            internal void HideCastsOfOperands(string operatorName)
            {
                if (operatorName is "$" or "@" or "$=" or "@=")
                {
                    HideCastToString(PeekToken);
                    HideCastToString(TokenAt((ushort)(PeekToken.Position + PeekToken.Size)));
                    return;
                }

                if (!(operatorName is "+" or "-" or "*" or "/" or "%" or "**"
                        or "==" or "!=" or "~=" or "<" or ">" or "<=" or ">="
                        or "+=" or "-=" or "*=" or "/="
                        or "&" or "|" or "^" or "<<" or ">>" or ">>>"))
                    return;

                var left = PeekToken;
                var right = TokenAt((ushort)(left.Position + left.Size));
                // Without its casts, float(A) / float(B) is a division of integers.
                if (IsCastToFloat(left) && IsCastToFloat(right))
                    return;

                // A byte can be multiplied by a byte or a float.
                if (operatorName == "*=" && right is PrimitiveCastToken { CastOpCode: CastToken.ByteToFloat })
                    return;

                HideWideningCast(left);
                HideWideningCast(right);
            }

            private static bool IsCastToFloat(Token? token)
            {
                return token is PrimitiveCastToken { CastOpCode: CastToken.ByteToFloat or CastToken.IntToFloat };
            }
        }
    }
}
