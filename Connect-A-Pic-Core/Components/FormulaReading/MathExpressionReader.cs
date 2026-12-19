using CAP_Core.Components;
using CAP_Core.Components.Core;
using CAP_Core.Components.FormulaReading;
using MathNet.Numerics;
using NCalc;
using System.Globalization;
using System.Linq.Dynamic.Core;
using System.Numerics;
using System.Text.RegularExpressions;
using YamlDotNet.Core;

namespace CAP_Core.Grid.FormulaReading
{
    public static partial class MathExpressionReader
    {
        public static int ExtractIdentifierNumber(string Identifier)
        {
            // Regular expression pattern: 
            // - ^[a-zA-Z]+ for one or more letters at the beginning of the string
            // - (\d+)$ for capturing one or more digits at the end of the string
            var match = Regex.Match(Identifier, @"^[a-zA-Z]+(\d+)$");

            if (match.Success)
            {
                return int.Parse(match.Groups[1].Value);
            }
            else
            {
                throw new InvalidParameterException();
            }
        }
        public static Dictionary<string, Guid> CreateMapFromSliders(List<Slider> sliders)
        {
            var map = new Dictionary<string, Guid>();
            foreach (var slider in sliders)
            {
                string key = $"{ParameterIdentifiers.SliderParameterIdentifier}{slider.Number}".ToUpper(); // e.g. "SLIDER1"
                map[key] = slider.ID;
            }
            return map;
        }

        /// <summary>
        /// Builds the formula delegate for an S-matrix entry, or returns <c>null</c> when the
        /// entry is a plain number. Only slider parameters may appear in a formula.
        /// </summary>
        /// <exception cref="FieldDependentFormulaException">The formula references a pin field value.</exception>
        public static ConnectionFunction? ConvertToDelegate(string realOrFormula, List<Slider> allSlidersInComponent)
        {
            // a formula (slider-parametrised entry) or just a constant number
            if (Double.TryParse(realOrFormula, out _) == false)
            {
                return ConvertToDelegate(realOrFormula, CreateMapFromSliders(allSlidersInComponent));
            }
            return null;
        }

        /// <summary>
        /// Resolves the slider parameters an expression uses to their GUIDs, in order of
        /// first use. A reference to a pin field value (<c>PIN&lt;n&gt;</c>) would make the
        /// S-matrix depend on the optical field, i.e. nonlinear; such formulas are rejected.
        /// </summary>
        /// <exception cref="FieldDependentFormulaException">The expression references a pin field value.</exception>
        /// <exception cref="InvalidOperationException">The expression references an unknown parameter.</exception>
        public static Dictionary<string, Guid> ExtractParameterGuids(string expressionDraft,
            Dictionary<string, Guid> sliderParameterNameToGuidMap)
        {
            var regex = new Regex(@"[A-Z]+[0-9]+");
            var matches = regex.Matches(expressionDraft);

            Dictionary<string, Guid> usedParameterGuids = new();
            foreach (Match match in matches)
            {
                string parameterName = match.Value;
                if (parameterName.StartsWith(ParameterIdentifiers.PinParameterIdentifier, StringComparison.Ordinal))
                {
                    throw new FieldDependentFormulaException(expressionDraft, parameterName);
                }
                if (sliderParameterNameToGuidMap.TryGetValue(parameterName, out Guid parameterGuid))
                {
                    usedParameterGuids.TryAdd(parameterName, parameterGuid);
                }
                else
                {
                    throw new InvalidOperationException($"Parameter name '{parameterName}' could not be found in any provided parameter name to Guid map.");
                }
            }
            return usedParameterGuids;
        }
        /// <summary>Builds the formula delegate for an S-matrix entry from its slider parameter map.</summary>
        /// <exception cref="FieldDependentFormulaException">The formula references a pin field value.</exception>
        public static ConnectionFunction ConvertToDelegate(string expressionDraft,
                Dictionary<string, Guid> sliderParameterNameToGuidMap)
        {
            expressionDraft = MakePlaceHoldersUpperCase(expressionDraft);
            var expression = ComplexMath.CreateExpressionWithCustomFunctions(expressionDraft);
            
            // create a list of Guids for all used parameters in the correct order so that the caller can later provide the correct values from his dictionaries
            var usedParameterGuidMap = ExtractParameterGuids(expressionDraft, sliderParameterNameToGuidMap);
            // add all parameters to the expression for reference
            foreach (var key in usedParameterGuidMap.Keys)
            {
                expression.Parameters.Add(key, null);
            }

            var connectionFunction = new ConnectionFunction(
                (freshlyInsertedParameters) => ExecuteExpressionFromDraft(expressionDraft, freshlyInsertedParameters, expression.Parameters.Keys.ToList()),
                expressionDraft,
                usedParameterGuidMap.Select(p => p.Value).ToList()
            );

            return connectionFunction;
        }

        private static Complex ExecuteExpressionFromDraft(string expressionDraft, List<object> freshlyInsertedParameters, List<string> expressionVariableKeys)
        {
            var expression = ComplexMath.CreateExpressionWithCustomFunctions(expressionDraft);
            // check if number of parameters is correct
            if (expressionVariableKeys.Count != freshlyInsertedParameters.Count)
                throw new InvalidOperationException($"Parameter count mismatch. Expected {expressionVariableKeys.Count}, but got {freshlyInsertedParameters.Count} in function {expressionDraft}");

            // assign parameter values
            int index = 0;
            foreach (string parameterName in expressionVariableKeys)
            {
                expression.Parameters[parameterName] = freshlyInsertedParameters[index];
                index++;
            }

            // run the expression
            var result = expression.Evaluate();
            if (result == null)
                throw new InvalidOperationException("Formula cannot be computed: " + expressionDraft);

            return (Complex)result;
        }

        public static string MakePlaceHoldersUpperCase(string expression)
        {
            foreach (var identifier in ParameterIdentifiers.All)
            {
                expression = Regex.Replace(expression, identifier.ToLower(), identifier, RegexOptions.IgnoreCase);
            }
            return expression;
        }
    }
}