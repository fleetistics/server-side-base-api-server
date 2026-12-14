using api_server.AiCore;
using Shouldly;

namespace api_server.IntegrationTests;

/// <summary>
/// The AI masker (AiCore/Masking): names, e-mails and phones become placeholders before text goes to the model vendor, and come back afterwards.
/// The cases are the ones the mf5 prototype measured (Handoff_masker.md), with this project's entity kinds. Pure, no database. Invented data only.
/// </summary>
public sealed class AiEntityMaskerTests
{
	private static readonly MaskEntity Truck12 = new() { Key = "12", Kind = MaskKind.Vehicle, Name = "Truck 12", Ids = ["ABC-1234", "G9ZX12345678"] };
	private static readonly MaskEntity Truck120 = new() { Key = "120", Kind = MaskKind.Vehicle, Name = "Truck 120" };
	private static readonly MaskEntity Mini = new() { Key = "7", Kind = MaskKind.Vehicle, Name = "10 - LR BR Green Mini" };
	private static readonly MaskEntity Nine1 = new() { Key = "91", Kind = MaskKind.Vehicle, Name = "Truck 9" };
	private static readonly MaskEntity Nine2 = new() { Key = "92", Kind = MaskKind.Vehicle, Name = "Truck 9" };
	private static readonly MaskEntity Maria = new() { Key = "5", Kind = MaskKind.Person, Name = "Maria Lopez", Partials = ["Maria", "Lopez"] };
	private static readonly MaskEntity Acme = new() { Key = "33", Kind = MaskKind.Company, Name = "Acme Plumbing" };
	private static readonly MaskEntity Houston = new() { Key = "4", Kind = MaskKind.Group, Name = "Houston" };
	private static readonly MaskEntity Sales = new() { Key = "6", Kind = MaskKind.Group, Name = "Sales" };
	private static readonly MaskEntity Maintenance = new() { Key = "8", Kind = MaskKind.Group, Name = "Maintenance Crew" };

	private static EntityMasker masker(params string[] neverMask) =>
		new([Truck12, Truck120, Mini, Nine1, Nine2, Maria, Acme, Houston, Sales, Maintenance], EntityMaskerOptions.Recommended, neverMask);

	[Fact]
	public void A_vehicle_name_and_its_plate_become_one_placeholder_and_come_back_as_the_name()
	{
		var m = masker();
		var result = m.Mask("Is Truck 12 (plate ABC-1234) still idling?");

		result.Text.ShouldBe("Is [VEHICLE_1] (plate [VEHICLE_1]) still idling?");
		m.Restore("[VEHICLE_1] idled 3 h.").ShouldBe("Truck 12 idled 3 h.");
		m.PlaceholderCount.ShouldBe(1);
	}

	[Fact]
	public void Truck_12_never_takes_Truck_120_and_spacing_and_case_do_not_matter()
	{
		var m = masker();
		m.Mask("truck120 and TRUCK-12").Text.ShouldBe("[VEHICLE_1] and [VEHICLE_2]");
		m.Restore("[VEHICLE_1], [VEHICLE_2]").ShouldBe("Truck 120, Truck 12");
	}

	[Fact]
	public void Two_vehicles_with_one_name_are_flagged_ambiguous_and_come_back_as_typed()
	{
		var m = masker();
		var result = m.Mask("Where is truck 9?");
		result.Text.ShouldBe("Where is [VEHICLE_1?]?");
		result.Hits.Single().Ambiguous.ShouldBeTrue();
		m.Restore("[VEHICLE_1?] is parked.").ShouldBe("truck 9 is parked.");
	}

	[Fact]
	public void A_full_name_masks_and_a_lone_first_name_only_when_capitalised()
	{
		var m = masker();
		m.Mask("Hours of Maria Lopez and Maria's van").Text.ShouldBe("Hours of [PERSON_1] and [PERSON_1]'s van");
		masker().Mask("hola maria").Text.ShouldBe("hola maria");
	}

	[Fact]
	public void A_contact_company_is_masked_without_a_cue()
	{
		masker().Mask("Follow up with Acme Plumbing on the quote").Text.ShouldBe("Follow up with [COMPANY_1] on the quote");
	}

	[Fact]
	public void A_group_is_masked_only_with_a_cue_word_and_an_everyday_word_never()
	{
		masker().Mask("Fuel use in the Houston group").Text.ShouldBe("Fuel use in the [GROUP_1] group");
		masker().Mask("Houston fuel use last month").Text.ShouldBe("Houston fuel use last month");     // no cue: the known price of the cue rule
		masker().Mask("Sales were up for the sales team").Text.ShouldBe("Sales were up for the sales team"); // "sales" is an everyday word
	}

	[Fact]
	public void A_never_mask_phrase_stays_readable_even_when_a_group_has_that_name()
	{
		masker().Mask("How do I open the Maintenance Crew page in the Maintenance Crew group?").Text
			.ShouldBe("How do I open the Maintenance Crew page in the [GROUP_1] group?");   // the first has no cue; the second has one
		masker("Maintenance Crew").Mask("How do I open the Maintenance Crew page in the Maintenance Crew group?").Text
			.ShouldBe("How do I open the Maintenance Crew page in the Maintenance Crew group?");
	}

	[Fact]
	public void A_vehicle_typo_with_the_same_digits_is_masked_and_a_different_number_is_not()
	{
		masker().Mask("Is Truk 12 moving?").Text.ShouldBe("Is [VEHICLE_1] moving?");
		masker().Mask("Is Truk 13 moving?").Text.ShouldBe("Is Truk 13 moving?");
	}

	[Fact]
	public void A_vehicle_with_middle_words_left_out_is_masked()
	{
		var m = masker();
		m.Mask("Service history of 10 LR Mini").Text.ShouldBe("Service history of [VEHICLE_1]");
		m.Restore("[VEHICLE_1]").ShouldBe("10 - LR BR Green Mini");
	}

	[Fact]
	public void Emails_and_phones_are_masked_and_a_date_is_not_a_phone()
	{
		var m = masker();
		m.Mask("Mail dana@example.test or call (813) 555-0100 about (2026-11-17").Text
			.ShouldBe("Mail [EMAIL_1] or call [PHONE_1] about (2026-11-17");
		m.Restore("[EMAIL_1] / [PHONE_1]").ShouldBe("dana@example.test / (813) 555-0100");
	}

	[Fact]
	public void A_possessive_after_a_short_name_does_not_leak()
	{
		var one = new MaskEntity { Key = "1", Kind = MaskKind.Vehicle, Name = "Truck 1" };
		new EntityMasker([one]).Mask("Truck 1's battery").Text.ShouldBe("[VEHICLE_1]'s battery");
	}

	[Fact]
	public void A_placeholder_for_a_known_entity_is_the_one_its_name_gets_in_free_text()
	{
		var m = masker();
		var fromRecord = m.PlaceholderFor(Maria);
		m.Mask("What about Maria Lopez?").Text.ShouldBe($"What about {fromRecord}?");
		m.PlaceholderFor(Truck12).ShouldBe("[VEHICLE_1]");
		m.PlaceholderFor(Truck12).ShouldBe("[VEHICLE_1]");
		m.Restore($"{fromRecord} drove [VEHICLE_1]").ShouldBe("Maria Lopez drove Truck 12");
	}

	[Fact]
	public void Placeholders_the_masker_never_issued_or_without_brackets_are_reported()
	{
		var m = masker();
		m.PlaceholderFor(Truck12);

		m.UnknownPlaceholders("[VEHICLE_1] is fine").ShouldBeEmpty();
		m.UnknownPlaceholders("[VEHICLE_1] and [VEHICLE_9]").ShouldBe(["[VEHICLE_9]"]);
		m.UnknownPlaceholders("VEHICLE_1 needs a battery").ShouldBe(["VEHICLE_1"]);
		m.Restore("[VEHICLE_9] stays").ShouldBe("[VEHICLE_9] stays");
	}

	[Fact]
	public void A_json_document_has_its_strings_masked_except_the_kind_fields()
	{
		var m = masker();
		var json = m.MaskJson("""{"kind":"Truck 12","rows":[{"label":"Truck 12","note":"call 813-555-0100"}]}""");
		json.ShouldBe("""{"kind":"Truck 12","rows":[{"label":"[VEHICLE_1]","note":"call [PHONE_1]"}]}""");
	}

	[Fact]
	public void A_name_shorter_than_three_characters_is_a_known_miss()
	{
		var li = new MaskEntity { Key = "9", Kind = MaskKind.Person, Name = "Li", Partials = ["Li"] };
		new EntityMasker([li]).Mask("Hours of Li").Text.ShouldBe("Hours of Li");
	}
}
