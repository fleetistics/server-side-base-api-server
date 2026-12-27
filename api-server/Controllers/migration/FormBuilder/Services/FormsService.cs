using System.Text.Json;
using api_server.FleetManagement;
using db_model.FormBuilder;
using exs.Database.Commons.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace api_server.FormBuilder
{
	public enum FormOutcome
	{
		Done,
		FormNotFound,
		/// <summary>The sent Version is not the current one.</summary>
		FormChanged,
		/// <summary>Only a published form can be set active.</summary>
		FormNotPublished,
		/// <summary>The publish action is only for a form that was never published.</summary>
		FormAlreadyPublished,
		Invalid,
	}

	public sealed record FormResult(FormOutcome Outcome, FormDto? Value = null, Dictionary<string, string[]>? Errors = null);

	public sealed record FormQuery(short? StatusId, string? Search, string? Sort, bool Descending, int Page);

	/// <summary>The forms of a company and their versions. A published version is never written again.</summary>
	public interface IFormsService
	{
		Task<FormPageDto> ListAsync(int companyId, FormQuery query, CancellationToken cancellationToken);
		Task<FormResult> GetAsync(int companyId, int id, CancellationToken cancellationToken);
		Task<FormResult> CreateAsync(int companyId, int userId, FormCreateDto request, CancellationToken cancellationToken);
		Task<FormResult> UpdateAsync(int companyId, int userId, int id, FormUpdateDto request, CancellationToken cancellationToken);
		Task<FormResult> SetStatusAsync(int companyId, int userId, int id, FormStatusDto request, CancellationToken cancellationToken);
		Task<FormResult> PublishAsync(int companyId, int userId, int id, string version, CancellationToken cancellationToken);
		Task<FormResult> DuplicateAsync(int companyId, int userId, int id, CancellationToken cancellationToken);
		Task<FormResult> DeleteAsync(int companyId, int userId, int id, string version, CancellationToken cancellationToken);
	}

	public sealed class FormsService : IFormsService
	{
		public FormsService(IRepository repository, TimeProvider time, ILogger<FormsService> logger)
		{
			mRepository = repository;
			mTime = time;
			mLogger = logger;
		}

		public async Task<FormPageDto> ListAsync(int companyId, FormQuery query, CancellationToken cancellationToken)
		{
			var forms = Forms(companyId);
			var byStatus = await forms.GroupBy(f => f.StatusId).Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(g => g.Key, g => g.Count, cancellationToken);

			var versions = mRepository.GetQueryable<CompanyFormVersion>().AsNoTracking();
			var fields = mRepository.GetQueryable<CompanyFormField>().AsNoTracking();
			var rows = from f in forms
					   join v in versions on new { FormId = f.Id, Number = f.LatestNumber } equals new { v.FormId, v.Number }
					   select new { Form = f, Version = v };
			if (query.StatusId is { } status) rows = rows.Where(r => r.Form.StatusId == status);
			if (WorkOrderRules.Text(query.Search) is { } search)
			{
				var pattern = "%" + search.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_") + "%";
				var categories = Enumerable.Range(1, FormCategory.Max).Where(c => FormCategory.Names[c - 1].Contains(search, StringComparison.OrdinalIgnoreCase))
					.Select(c => (short)c).ToList();
				rows = rows.Where(r => EF.Functions.ILike(r.Version.Name, pattern, "\\")
					|| (r.Version.Description != null && EF.Functions.ILike(r.Version.Description, pattern, "\\"))
					|| categories.Contains(r.Version.CategoryId));
			}
			var total = await rows.CountAsync(cancellationToken);

			var down = query.Descending;
			var ordered = query.Sort switch
			{
				"name" => down ? rows.OrderByDescending(r => r.Version.Name.ToLower()) : rows.OrderBy(r => r.Version.Name.ToLower()),
				// By the name of the category and of the status, as they are shown.
				"category" => down
					? rows.OrderByDescending(r => r.Version.CategoryId == FormCategory.Delivery ? 1 : r.Version.CategoryId == FormCategory.General ? 2 : r.Version.CategoryId == FormCategory.Inspection ? 3 : r.Version.CategoryId == FormCategory.ServiceOrder ? 4 : 5)
					: rows.OrderBy(r => r.Version.CategoryId == FormCategory.Delivery ? 1 : r.Version.CategoryId == FormCategory.General ? 2 : r.Version.CategoryId == FormCategory.Inspection ? 3 : r.Version.CategoryId == FormCategory.ServiceOrder ? 4 : 5),
				"fields" => down ? rows.OrderByDescending(r => fields.Count(x => x.VersionId == r.Version.Id)) : rows.OrderBy(r => fields.Count(x => x.VersionId == r.Version.Id)),
				"status" => down
					? rows.OrderByDescending(r => r.Form.StatusId == FormStatus.Active ? 1 : r.Form.StatusId == FormStatus.Draft ? 2 : 3)
					: rows.OrderBy(r => r.Form.StatusId == FormStatus.Active ? 1 : r.Form.StatusId == FormStatus.Draft ? 2 : 3),
				"updated" => down ? rows.OrderByDescending(r => r.Form.UpdatedDate) : rows.OrderBy(r => r.Form.UpdatedDate),
				_ => rows.OrderByDescending(r => r.Form.UpdatedDate),
			};
			var page = await ordered.ThenByDescending(r => r.Form.Id).Skip((query.Page - 1) * FormLimits.PageSize).Take(FormLimits.PageSize)
				.Select(r => new { r.Form, r.Version, Fields = fields.Count(x => x.VersionId == r.Version.Id) })
				.ToListAsync(cancellationToken);

			return new FormPageDto
			{
				Items = page.Select(r => new FormRowDto
				{
					Id = r.Form.Id, Name = r.Version.Name, Description = r.Version.Description, CategoryId = r.Version.CategoryId, FieldCount = r.Fields,
					StatusId = r.Form.StatusId, WasPublished = r.Form.PublishedNumber != null, HasUnpublishedChanges = Unpublished(r.Form),
					UpdatedDate = r.Form.UpdatedDate, Version = WorkOrderRules.Version(r.Form.LatestUpdate),
				}).ToList(),
				TotalMatching = total,
				Counts = new FormCountsDto
				{
					All = byStatus.Values.Sum(),
					Draft = byStatus.GetValueOrDefault(FormStatus.Draft),
					Active = byStatus.GetValueOrDefault(FormStatus.Active),
					Inactive = byStatus.GetValueOrDefault(FormStatus.Inactive),
				},
			};
		}

		public async Task<FormResult> GetAsync(int companyId, int id, CancellationToken cancellationToken)
		{
			var form = await Forms(companyId).SingleOrDefaultAsync(f => f.Id == id, cancellationToken);
			if (form == null) return new(FormOutcome.FormNotFound);
			var version = await CurrentAsync(form, cancellationToken);
			var content = await ContentAsync(version, cancellationToken);
			var publishedDate = form.PublishedNumber is not { } number ? null
				: number == version.Number ? version.PublishedDate
				: await mRepository.GetQueryable<CompanyFormVersion>(v => v.FormId == id && v.Number == number).AsNoTracking().Select(v => v.PublishedDate).SingleOrDefaultAsync(cancellationToken);
			return new(FormOutcome.Done, new FormDto
			{
				Id = form.Id, StatusId = form.StatusId, PublishedNumber = form.PublishedNumber, PublishedDate = publishedDate, HasUnpublishedChanges = Unpublished(form),
				UpdatedDate = form.UpdatedDate, Version = WorkOrderRules.Version(form.LatestUpdate), Name = content.Name, Description = content.Description,
				CategoryId = content.CategoryId, LogoId = content.LogoId, LogoPosition = content.LogoPosition, LogoSize = content.LogoSize, Fields = content.Fields,
			});
		}

		public async Task<FormResult> CreateAsync(int companyId, int userId, FormCreateDto request, CancellationToken cancellationToken)
		{
			var content = Normalize(request);
			if (await LogoErrorAsync(companyId, content.LogoId, cancellationToken) is { } error) return error;
			var id = 0;
			await InTransactionAsync(async () =>
			{
				id = await InsertAsync(companyId, userId, content, request.Publish, cancellationToken);
				return new(FormOutcome.Done);
			}, cancellationToken);
			mLogger.LogInformation("Form {FormId} of company {CompanyId} was created", id, companyId);
			return await GetAsync(companyId, id, cancellationToken);
		}

		public Task<FormResult> UpdateAsync(int companyId, int userId, int id, FormUpdateDto request, CancellationToken cancellationToken) =>
			WriteAsync(companyId, id, request.Version!, async form =>
			{
				var content = Normalize(request);
				if (await LogoErrorAsync(companyId, content.LogoId, cancellationToken) is { } logoError) return logoError;
				if (await KeyErrorAsync(id, content, cancellationToken) is { } keyError) return keyError;

				var current = await CurrentAsync(form, cancellationToken, tracked: true);
				var now = Now();
				if (current.PublishedDate != null)
				{
					if (Same(content, await ContentAsync(current, cancellationToken)))
					{
						// Nothing to keep: no new version. Publishing it again only makes the form active.
						if (!request.Publish || form.StatusId == FormStatus.Active) return new(FormOutcome.Done);
						form.StatusId = FormStatus.Active;
						return await TouchAsync(form, userId, now, cancellationToken);
					}
					current = await InsertVersionAsync(id, form.LatestNumber + 1, content, cancellationToken);
					form.LatestNumber = current.Number;
				}
				else
				{
					Apply(current, content);
					// Only a draft comes here; its fields and their options are written anew.
					await mRepository.DbContext.Set<CompanyFormField>().Where(f => f.VersionId == current.Id).ExecuteDeleteAsync(cancellationToken);
					await InsertFieldsAsync(current.Id, content, cancellationToken);
				}
				if (request.Publish) Publish(form, current, userId, now);
				return await TouchAsync(form, userId, now, cancellationToken);
			}, cancellationToken);

		public Task<FormResult> SetStatusAsync(int companyId, int userId, int id, FormStatusDto request, CancellationToken cancellationToken) =>
			WriteAsync(companyId, id, request.Version!, async form =>
			{
				if (request.StatusId == FormStatus.Active && form.PublishedNumber == null) return new(FormOutcome.FormNotPublished);
				if (request.StatusId == form.StatusId) return new(FormOutcome.Done);
				form.StatusId = request.StatusId;
				return await TouchAsync(form, userId, Now(), cancellationToken);
			}, cancellationToken);

		public Task<FormResult> PublishAsync(int companyId, int userId, int id, string version, CancellationToken cancellationToken) =>
			WriteAsync(companyId, id, version, async form =>
			{
				if (form.PublishedNumber != null) return new(FormOutcome.FormAlreadyPublished);
				var draft = await CurrentAsync(form, cancellationToken, tracked: true);
				var content = await ContentAsync(draft, cancellationToken);
				var errors = FormRules.Validate(content, publishing: true);
				if (errors.Count > 0)
				{
					return new(FormOutcome.Invalid, Errors: errors.GroupBy(e => e.MemberNames.First()).ToDictionary(g => g.Key, g => g.Select(e => e.ErrorMessage!).ToArray()));
				}
				var now = Now();
				Publish(form, draft, userId, now);
				return await TouchAsync(form, userId, now, cancellationToken);
			}, cancellationToken);

		public async Task<FormResult> DuplicateAsync(int companyId, int userId, int id, CancellationToken cancellationToken)
		{
			var newId = 0;
			var result = await InTransactionAsync(async () =>
			{
				var form = await LockAsync(companyId, id, cancellationToken);
				if (form == null) return new(FormOutcome.FormNotFound);
				var content = await ContentAsync(await CurrentAsync(form, cancellationToken), cancellationToken);
				foreach (var field in content.Fields!)
				{
					field.Key = Guid.NewGuid();
					foreach (var option in field.Options!) option.Key = Guid.NewGuid();
				}
				content.Name = await CopyNameAsync(companyId, content.Name!, cancellationToken);
				newId = await InsertAsync(companyId, userId, content, publish: false, cancellationToken);
				return new(FormOutcome.Done);
			}, cancellationToken);
			if (result.Outcome != FormOutcome.Done) return result;
			mLogger.LogInformation("Form {FormId} of company {CompanyId} was copied from {SourceId}", newId, companyId, id);
			return await GetAsync(companyId, newId, cancellationToken);
		}

		public async Task<FormResult> DeleteAsync(int companyId, int userId, int id, string version, CancellationToken cancellationToken)
		{
			var result = await InTransactionAsync(async () =>
			{
				var form = await LockAsync(companyId, id, cancellationToken);
				if (form == null) return new(FormOutcome.FormNotFound);
				if (WorkOrderRules.Version(form.LatestUpdate) != version.Trim()) return new(FormOutcome.FormChanged);
				form.DeletedDate = Now();
				form.DeletedByUserId = userId;
				await mRepository.SaveAsync(cancellationToken);
				return new(FormOutcome.Done);
			}, cancellationToken);
			if (result.Outcome == FormOutcome.Done) mLogger.LogInformation("Form {FormId} of company {CompanyId} was deleted", id, companyId);
			return result;
		}

		/// <summary>Runs a change of one form: its row is locked, the Version is compared, and the form is answered as it is afterwards.</summary>
		private async Task<FormResult> WriteAsync(int companyId, int id, string version, Func<CompanyForm, Task<FormResult>> work, CancellationToken cancellationToken)
		{
			FormResult result;
			try
			{
				result = await InTransactionAsync(async () =>
				{
					var form = await LockAsync(companyId, id, cancellationToken);
					if (form == null) return new(FormOutcome.FormNotFound);
					if (WorkOrderRules.Version(form.LatestUpdate) != version.Trim()) return new(FormOutcome.FormChanged);
					return await work(form);
				}, cancellationToken);
			}
			catch (DbUpdateConcurrencyException)
			{
				mRepository.DbContext.ChangeTracker.Clear();
				return new(FormOutcome.FormChanged);
			}
			return result.Outcome == FormOutcome.Done ? await GetAsync(companyId, id, cancellationToken) : result;
		}

		/// <summary>The form, tracked and locked until the transaction ends; a second writer waits and then sees the new Version.</summary>
		private async Task<CompanyForm?> LockAsync(int companyId, int id, CancellationToken cancellationToken)
		{
			var locked = await mRepository.DbContext.Database.SqlQuery<int>($"""
				SELECT "Id" AS "Value" FROM company_form WHERE "Id" = {id} AND "CompanyId" = {companyId} AND "DeletedDate" IS NULL FOR UPDATE
				""").ToListAsync(cancellationToken);
			return locked.Count == 0 ? null : await mRepository.GetQueryable<CompanyForm>(f => f.Id == id).AsTracking().SingleAsync(cancellationToken);
		}

		private async Task<FormResult> TouchAsync(CompanyForm form, int userId, DateTime now, CancellationToken cancellationToken)
		{
			// Writing the row gives the form a new Version, also when only its fields changed.
			form.UpdatedDate = now;
			form.UpdatedByUserId = userId;
			await mRepository.SaveAsync(cancellationToken);
			return new(FormOutcome.Done);
		}

		private static void Publish(CompanyForm form, CompanyFormVersion version, int userId, DateTime now)
		{
			if (version.PublishedDate == null)
			{
				version.PublishedDate = now;
				version.PublishedByUserId = userId;
				form.PublishedNumber = version.Number;
			}
			form.StatusId = FormStatus.Active;
		}

		private async Task<int> InsertAsync(int companyId, int userId, FormContentDto content, bool publish, CancellationToken cancellationToken)
		{
			var now = Now();
			var form = new CompanyForm
			{
				CompanyId = companyId, StatusId = FormStatus.Draft, LatestNumber = 1, CreatedByUserId = userId, CreationDate = now, UpdatedByUserId = userId, UpdatedDate = now,
			};
			mRepository.Create(form);
			await mRepository.SaveAsync(cancellationToken);
			var version = await InsertVersionAsync(form.Id, 1, content, cancellationToken);
			if (publish)
			{
				Publish(form, version, userId, now);
				await mRepository.SaveAsync(cancellationToken);
			}
			return form.Id;
		}

		/// <summary>A new draft with its fields and options.</summary>
		private async Task<CompanyFormVersion> InsertVersionAsync(int formId, int number, FormContentDto content, CancellationToken cancellationToken)
		{
			var version = new CompanyFormVersion { FormId = formId, Number = number };
			Apply(version, content);
			mRepository.Create(version);
			await mRepository.SaveAsync(cancellationToken);
			await InsertFieldsAsync(version.Id, content, cancellationToken);
			return version;
		}

		private async Task InsertFieldsAsync(int versionId, FormContentDto content, CancellationToken cancellationToken)
		{
			var fields = content.Fields!.Select((f, i) => (Source: f, Row: new CompanyFormField
			{
				VersionId = versionId, FieldKey = f.Key, Order = i + 1, TypeId = f.TypeId, Label = f.Label!, Placeholder = f.Placeholder, HelpText = f.HelpText,
				IsRequired = f.IsRequired, IsHalfWidth = f.IsHalfWidth,
			})).ToList();
			foreach (var field in fields) mRepository.Create(field.Row);
			await mRepository.SaveAsync(cancellationToken);
			foreach (var field in fields)
			{
				foreach (var (option, i) in field.Source.Options!.Select((o, i) => (o, i)))
				{
					mRepository.Create(new CompanyFormFieldOption { FieldId = field.Row.Id, OptionKey = option.Key, Order = i + 1, Label = option.Label! });
				}
			}
			await mRepository.SaveAsync(cancellationToken);
		}

		private static void Apply(CompanyFormVersion version, FormContentDto content)
		{
			version.Name = content.Name!;
			version.Description = content.Description;
			version.CategoryId = content.CategoryId;
			version.LogoId = content.LogoId;
			version.LogoPosition = content.LogoPosition;
			version.LogoSize = content.LogoSize;
		}

		/// <summary>The content as it is stored: trimmed, without nulls in lists and labels.</summary>
		private static FormContentDto Normalize(FormContentDto d) => new()
		{
			Name = d.Name!.Trim(),
			Description = WorkOrderRules.Text(d.Description),
			CategoryId = d.CategoryId,
			LogoId = d.LogoId,
			LogoPosition = d.LogoPosition,
			LogoSize = d.LogoSize,
			Fields = (d.Fields ?? []).Select(f => new FormFieldDto
			{
				Key = f.Key, TypeId = f.TypeId, Label = WorkOrderRules.Text(f.Label) ?? "", Placeholder = WorkOrderRules.Text(f.Placeholder), HelpText = WorkOrderRules.Text(f.HelpText),
				IsRequired = f.IsRequired, IsHalfWidth = f.IsHalfWidth && FormFieldType.TakesAnswer(f.TypeId),
				Options = (f.Options ?? []).Select(o => new FormOptionDto { Key = o.Key, Label = WorkOrderRules.Text(o.Label) ?? "" }).ToList(),
			}).ToList(),
		};

		/// <summary>The stored content of one version, in two queries.</summary>
		private async Task<FormContentDto> ContentAsync(CompanyFormVersion version, CancellationToken cancellationToken)
		{
			var fields = mRepository.GetQueryable<CompanyFormField>(f => f.VersionId == version.Id).AsNoTracking();
			var rows = await fields.OrderBy(f => f.Order).ToListAsync(cancellationToken);
			var options = (await (from o in mRepository.GetQueryable<CompanyFormFieldOption>().AsNoTracking()
								  join f in fields on o.FieldId equals f.Id
								  orderby o.Order
								  select o).ToListAsync(cancellationToken)).ToLookup(o => o.FieldId);
			return new FormContentDto
			{
				Name = version.Name, Description = version.Description, CategoryId = version.CategoryId, LogoId = version.LogoId, LogoPosition = version.LogoPosition,
				LogoSize = version.LogoSize,
				Fields = rows.Select(f => new FormFieldDto
				{
					Key = f.FieldKey, TypeId = f.TypeId, Label = f.Label, Placeholder = f.Placeholder, HelpText = f.HelpText, IsRequired = f.IsRequired, IsHalfWidth = f.IsHalfWidth,
					Options = options[f.Id].Select(o => new FormOptionDto { Key = o.OptionKey, Label = o.Label }).ToList(),
				}).ToList(),
			};
		}

		private static bool Same(FormContentDto a, FormContentDto b) => JsonSerializer.Serialize(a) == JsonSerializer.Serialize(b);

		private Task<CompanyFormVersion> CurrentAsync(CompanyForm form, CancellationToken cancellationToken, bool tracked = false)
		{
			var query = mRepository.GetQueryable<CompanyFormVersion>(v => v.FormId == form.Id && v.Number == form.LatestNumber);
			return (tracked ? query.AsTracking() : query.AsNoTracking()).SingleAsync(cancellationToken);
		}

		private async Task<FormResult?> LogoErrorAsync(int companyId, int? logoId, CancellationToken cancellationToken)
		{
			if (logoId == null || await mRepository.GetQueryable<CompanyFormLogo>(l => l.Id == logoId && l.CompanyId == companyId).AsNoTracking().AnyAsync(cancellationToken))
			{
				return null;
			}
			return new(FormOutcome.Invalid, Errors: new() { ["LogoId"] = ["That logo is not available."] });
		}

		/// <summary>A field key keeps its kind over the published versions, so that answers stay comparable.</summary>
		private async Task<FormResult?> KeyErrorAsync(int formId, FormContentDto content, CancellationToken cancellationToken)
		{
			var keys = content.Fields!.Select(f => f.Key).ToList();
			var earlier = await (from f in mRepository.GetQueryable<CompanyFormField>().AsNoTracking()
								 join v in mRepository.GetQueryable<CompanyFormVersion>().AsNoTracking() on f.VersionId equals v.Id
								 where v.FormId == formId && v.PublishedDate != null && keys.Contains(f.FieldKey)
								 select new { f.FieldKey, f.TypeId }).Distinct().ToListAsync(cancellationToken);
			var errors = content.Fields!.Select((f, i) => (f, i)).Where(x => earlier.Any(e => e.FieldKey == x.f.Key && e.TypeId != x.f.TypeId))
				.ToDictionary(x => $"Fields[{x.i}].TypeId", _ => new[] { "A field cannot change its kind. Remove it and add a new one." });
			return errors.Count == 0 ? null : new(FormOutcome.Invalid, Errors: errors);
		}

		/// <summary>"X (Copy)", then "X (Copy 2)" and so on, cut to the length of a name.</summary>
		private async Task<string> CopyNameAsync(int companyId, string name, CancellationToken cancellationToken)
		{
			var taken = new HashSet<string>(await (from f in Forms(companyId)
												   join v in mRepository.GetQueryable<CompanyFormVersion>().AsNoTracking()
													   on new { FormId = f.Id, Number = f.LatestNumber } equals new { v.FormId, v.Number }
												   where v.Name.Contains("(Copy")
												   select v.Name).ToListAsync(cancellationToken), StringComparer.OrdinalIgnoreCase);
			for (var n = 1; ; n++)
			{
				var suffix = n == 1 ? " (Copy)" : $" (Copy {n})";
				var room = FormLimits.Name - suffix.Length;
				var start = name.Length <= room ? name : name[..(char.IsHighSurrogate(name[room - 1]) ? room - 1 : room)].TrimEnd();
				if (!taken.Contains(start + suffix)) return start + suffix;
			}
		}

		private async Task<FormResult> InTransactionAsync(Func<Task<FormResult>> work, CancellationToken cancellationToken)
		{
			var db = mRepository.DbContext;
			var result = new FormResult(FormOutcome.Done);
			await db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
			{
				db.ChangeTracker.Clear();
				await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
				result = await work();
				if (result.Outcome == FormOutcome.Done) await transaction.CommitAsync(cancellationToken);
			});
			db.ChangeTracker.Clear();
			return result;
		}

		private IQueryable<CompanyForm> Forms(int companyId) =>
			mRepository.GetQueryable<CompanyForm>(f => f.CompanyId == companyId && f.DeletedDate == null).AsNoTracking();

		private static bool Unpublished(CompanyForm form) => form.PublishedNumber != null && form.LatestNumber != form.PublishedNumber;

		private DateTime Now() => mTime.GetUtcNow().UtcDateTime;

		private readonly IRepository mRepository;
		private readonly TimeProvider mTime;
		private readonly ILogger<FormsService> mLogger;
	}
}
