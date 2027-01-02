using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

namespace Sekani.Integrations.TreeSitter;

internal sealed class HighlightPredicates
{
	private readonly TSQuery _query;
	private readonly List<TextPredicate> _textPredicates = [];
	private readonly List<Range> _patternData = [];

	public HighlightPredicates(TSQuery query)
	{
		_query = query;
		ParsePatternPredicates();
	}

	public ReadOnlySpan<TextPredicate> ForPattern(int patternIndex) =>
		CollectionsMarshal.AsSpan(_textPredicates)[_patternData[patternIndex]];

	private unsafe void ParsePatternPredicates()
	{
		var patterns = _query.pattern_count();
		for (uint i = 0; i < patterns; i++)
		{
			ReadOnlySpan<TSQueryPredicateStep> predicateSteps = new(
				(TSQueryPredicateStep*)_query.predicates_for_pattern(i, out uint length),
				(int)length);
			int start = 0;
			var text_predicate_start = _textPredicates.Count;
			for (int j = 0; j < predicateSteps.Length; j++)
			{
				if (predicateSteps[j].type != TSQueryPredicateStepType.TSQueryPredicateStepTypeDone)
					continue;
				var predicate = predicateSteps[start..j];
				if (!predicate.IsEmpty)
				{
					ParsePredicate(predicate);
				}
				start = j + 1;
			}
			_patternData.Add((new(text_predicate_start, _textPredicates.Count)));
		}
	}
	//Borrowed shamelessly from tree-house
	private void ParsePredicate(ReadOnlySpan<TSQueryPredicateStep> predicateSteps)
	{
		if (predicateSteps[0].type != TSQueryPredicateStepType.TSQueryPredicateStepTypeString) return;
		var predicate = new Predicate(predicateSteps, _query);
		if (predicate.Matches("eq?", "not-eq?", "any-eq?", "any-not-eq?"))
		{
			if (predicate.Args.Length != 2) return;
			var capture_idx = predicate.Args[0];
			if (capture_idx.type != TSQueryPredicateStepType.TSQueryPredicateStepTypeCapture) return;
			var arg2 = predicate.Args[1];
			var negated = predicate.Matches("not-eq?", "any-not-eq?");
			var match_all = predicate.Matches("eq?", "not-eq?");
			if (arg2.type != TSQueryPredicateStepType.TSQueryPredicateStepTypeCapture && arg2.type != TSQueryPredicateStepType.TSQueryPredicateStepTypeString) return;
			ITextPredicateKind kind = arg2.type switch
			{
				TSQueryPredicateStepType.TSQueryPredicateStepTypeCapture => new EqualCapture(arg2.value_id),
				TSQueryPredicateStepType.TSQueryPredicateStepTypeString => new EqualString(arg2.value_id),
				_ => throw new ArgumentOutOfRangeException()
			};
			_textPredicates.Add(new(capture_idx.value_id, kind, negated, match_all));
		}
		else if (predicate.Matches("match?", "not-match?", "any-match?", "any-not-match?"))
		{
			if (predicate.Args.Length != 2) return;
			var capture_idx = predicate.Args[0];
			if (capture_idx.type != TSQueryPredicateStepType.TSQueryPredicateStepTypeCapture) return;
			if (predicate.Args[1].type != TSQueryPredicateStepType.TSQueryPredicateStepTypeString) return;
			var regex = _query.string_value_for_id(predicate.Args[1].value_id, out _);
			var negated = predicate.Matches("not-match?", "any-not-match?");
			var match_all = predicate.Matches("match?", "not-match?");
			var regexVal = new Regex(regex);
			_textPredicates.Add(new(capture_idx.value_id, new MatchString(regexVal), negated, match_all));
		}

		else if (predicate.Matches("any-of?", "not-any-of?"))
		{
			if (predicate.Args.Length < 1) return;
			var capture_idx = predicate.Args[0];
			if (capture_idx.type != TSQueryPredicateStepType.TSQueryPredicateStepTypeCapture) return;
			var negated = predicate.Matches("not-any-of?");
			var values = new string[predicate.Args.Length - 1];
			for (int i = 1; i < predicate.Args.Length; i++)
			{
				var arg = predicate.Args[i];
				if (arg.type != TSQueryPredicateStepType.TSQueryPredicateStepTypeString) return;
				values[i - 1] = _query.string_value_for_id(arg.value_id, out _);
			}
			_textPredicates.Add(new(capture_idx.value_id, new AnyString([.. values]), negated, false));
		}
	}
}

internal readonly ref struct Predicate
{
	public readonly ReadOnlySpan<TSQueryPredicateStep> Args;
	public readonly string Name;
	public Predicate(ReadOnlySpan<TSQueryPredicateStep> steps, TSQuery _query)
	{
		Name = _query.string_value_for_id(steps[0].value_id, out _);
		Args = steps[1..];
	}

	public bool Matches(params string[] names)
	{
		return names.Contains(Name);
	}
}
