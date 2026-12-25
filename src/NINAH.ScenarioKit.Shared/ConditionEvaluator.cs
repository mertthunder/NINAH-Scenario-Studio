using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace NINAH.ScenarioKit.Shared
{
    public interface IConditionContext
    {
        int ComboBitmask { get; }
        int Tension { get; }
        int Energy { get; }
        bool IsVisitor(string characterId);
        bool IsAlive(string characterId);
        bool IsAdmitted(string characterId);
        bool WasShot(string characterId);
        bool HasFlag(string flag);
        bool HasAsked(string topic);
        int TotalVisitors { get; }
        int TotalCharacters { get; }
    }

    /// <summary>
    /// Safe, zero-eval condition expression evaluator shared by both the Unity runtime mod
    /// and the Studio .exe live pathway highlighter / playtester.
    /// Supports: &&, ||, !, parentheses, and predicates:
    ///   isVisitor(id), isHuman(id), isAlive(id), isAdmitted(id), wasShot(id),
    ///   flag(name), asked(topic), allVisitors(), allHumans(),
    ///   tension >= N, tension == N, combo == N, energy > 0
    /// </summary>
    public static class ConditionEvaluator
    {
        public static bool Evaluate(string expression, IConditionContext ctx)
        {
            if (string.IsNullOrWhiteSpace(expression)) return true;
            if (ctx == null) return false;

            string expr = expression.Trim();
            try
            {
                return EvalOr(expr, ctx);
            }
            catch
            {
                return false;
            }
        }

        private static bool EvalOr(string expr, IConditionContext ctx)
        {
            var parts = SplitTopLevel(expr, "||");
            if (parts.Count > 1)
            {
                foreach (var p in parts)
                    if (EvalAnd(p, ctx)) return true;
                return false;
            }
            return EvalAnd(expr, ctx);
        }

        private static bool EvalAnd(string expr, IConditionContext ctx)
        {
            var parts = SplitTopLevel(expr, "&&");
            if (parts.Count > 1)
            {
                foreach (var p in parts)
                    if (!EvalUnary(p, ctx)) return false;
                return true;
            }
            return EvalUnary(expr, ctx);
        }

        private static bool EvalUnary(string expr, IConditionContext ctx)
        {
            expr = expr.Trim();
            if (expr.StartsWith("(") && expr.EndsWith(")") && IsMatchingOuterParen(expr))
                return EvalOr(expr.Substring(1, expr.Length - 2), ctx);

            if (expr.StartsWith("!"))
                return !EvalUnary(expr.Substring(1), ctx);

            return EvalAtom(expr, ctx);
        }

        private static bool EvalAtom(string atom, IConditionContext ctx)
        {
            atom = atom.Trim();
            if (atom.Equals("true", StringComparison.OrdinalIgnoreCase)) return true;
            if (atom.Equals("false", StringComparison.OrdinalIgnoreCase)) return false;

            // Numeric comparisons: tension >= 2, combo == 1, energy > 0, visitors >= 2
            var cmp = Regex.Match(atom, @"^(tension|combo|energy|visitors)\s*(==|!=|>=|<=|>|<)\s*(-?\d+)$", RegexOptions.IgnoreCase);
            if (cmp.Success)
            {
                int lhs = cmp.Groups[1].Value.ToLowerInvariant() switch
                {
                    "tension" => ctx.Tension,
                    "combo" => ctx.ComboBitmask,
                    "energy" => ctx.Energy,
                    "visitors" => ctx.TotalVisitors,
                    _ => 0
                };
                int rhs = int.Parse(cmp.Groups[3].Value);
                return cmp.Groups[2].Value switch
                {
                    "==" => lhs == rhs,
                    "!=" => lhs != rhs,
                    ">=" => lhs >= rhs,
                    "<=" => lhs <= rhs,
                    ">" => lhs > rhs,
                    "<" => lhs < rhs,
                    _ => false
                };
            }

            // Function calls: isVisitor("michael") / isVisitor(michael)
            var fn = Regex.Match(atom, @"^([a-zA-Z_][a-zA-Z0-9_]*)\s*\(([^)]*)\)$");
            if (fn.Success)
            {
                string name = fn.Groups[1].Value.ToLowerInvariant();
                string arg = fn.Groups[2].Value.Trim().Trim('"', '\'');
                return name switch
                {
                    "isvisitor" => ctx.IsVisitor(arg),
                    "ishuman" => !ctx.IsVisitor(arg),
                    "isalive" => ctx.IsAlive(arg),
                    "isdead" => !ctx.IsAlive(arg),
                    "isadmitted" => ctx.IsAdmitted(arg),
                    "wasshot" => ctx.WasShot(arg),
                    "flag" or "hasflag" => ctx.HasFlag(arg),
                    "asked" or "hasasked" => ctx.HasAsked(arg),
                    "allvisitors" => ctx.TotalCharacters > 0 && ctx.TotalVisitors == ctx.TotalCharacters,
                    "allhumans" => ctx.TotalVisitors == 0,
                    "hasenergy" => ctx.Energy > 0,
                    _ => false
                };
            }

            return false;
        }

        private static List<string> SplitTopLevel(string expr, string op)
        {
            var result = new List<string>();
            int depth = 0;
            int last = 0;
            for (int i = 0; i <= expr.Length - op.Length; i++)
            {
                char c = expr[i];
                if (c == '(') depth++;
                else if (c == ')') depth--;
                else if (depth == 0 && expr.Substring(i, op.Length) == op)
                {
                    result.Add(expr.Substring(last, i - last));
                    last = i + op.Length;
                    i += op.Length - 1;
                }
            }
            if (result.Count > 0)
                result.Add(expr.Substring(last));
            return result;
        }

        private static bool IsMatchingOuterParen(string expr)
        {
            int depth = 0;
            for (int i = 0; i < expr.Length; i++)
            {
                if (expr[i] == '(') depth++;
                else if (expr[i] == ')') depth--;
                if (depth == 0 && i < expr.Length - 1) return false;
            }
            return depth == 0;
        }
    }
}
