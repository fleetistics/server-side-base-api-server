using api_server.Controllers.Base;
using Microsoft.AspNetCore.Mvc;

namespace api_server.Inventory
{
	/// <summary>The answers that the controllers of stock, check-outs and kits share.</summary>
	public abstract class InventoryController : AuthAPIController
	{
		protected IActionResult UnknownShow() =>
			FailFields(StatusCodes.Status400BadRequest, "ValidationFailed", "Check the entries.", new Dictionary<string, string[]> { ["Show"] = ["There is no such filter."] });

		protected IActionResult Respond<T>(StockResult<T> result) => result.Outcome == StockOutcome.Done ? Ok(result.Value) : Failure(result.Outcome, result.Errors, result.Message);

		protected ObjectResult Failure(StockOutcome outcome, IDictionary<string, string[]>? errors, string? message)
		{
			var (status, text) = outcome switch
			{
				StockOutcome.Invalid => (StatusCodes.Status400BadRequest, "Check the highlighted fields."),
				StockOutcome.StockItemNotFound => (StatusCodes.Status404NotFound, "That item does not exist."),
				StockOutcome.StockLocationNotFound => (StatusCodes.Status404NotFound, "That location does not exist."),
				StockOutcome.ItemChanged => (StatusCodes.Status409Conflict, "Someone else changed this item. Load it again."),
				StockOutcome.NotEnoughStock => (StatusCodes.Status409Conflict, "There is not enough on hand."),
				StockOutcome.ItemNotAdjustable => (StatusCodes.Status409Conflict, "A service or an archived item has no quantity to adjust."),
				StockOutcome.StockLeft => (StatusCodes.Status409Conflict, "Remove the stock first."),
				StockOutcome.UnitsOut => (StatusCodes.Status409Conflict, "Units are checked out. Return them first."),
				StockOutcome.UnitsOnOrder => (StatusCodes.Status409Conflict, "Units are on order. Receive them or close the order first."),
				StockOutcome.PartNumberTaken => (StatusCodes.Status409Conflict, "That part number is already used."),
				StockOutcome.ProductAlreadyInStock => (StatusCodes.Status409Conflict, "This product is already in stock."),
				StockOutcome.LocationNameTaken => (StatusCodes.Status409Conflict, "A location with this name exists."),
				StockOutcome.FileNotFound => (StatusCodes.Status404NotFound, "There is no such file."),
				StockOutcome.FileMissing => (StatusCodes.Status404NotFound, "The file is no longer available."),
				StockOutcome.FileRejected => (StatusCodes.Status400BadRequest, "Choose a picture of at most 2 MB, or for the specification also a PDF of at most 10 MB."),
				StockOutcome.FileStorageUnavailable => (StatusCodes.Status503ServiceUnavailable, "Files are not available at the moment."),
				StockOutcome.AssemblyNotFound => (StatusCodes.Status404NotFound, "That kit does not exist."),
				StockOutcome.AssemblyChanged => (StatusCodes.Status409Conflict, "Someone else changed this kit. Load it again."),
				StockOutcome.AssemblyArchived => (StatusCodes.Status409Conflict, "This kit was deleted."),
				StockOutcome.AssemblyCodeTaken => (StatusCodes.Status409Conflict, "That code is already used."),
				StockOutcome.CheckoutNotFound => (StatusCodes.Status404NotFound, "That check-out does not exist."),
				StockOutcome.AlreadyReturned => (StatusCodes.Status409Conflict, "This was already returned."),
				StockOutcome.PersonLeft => (StatusCodes.Status409Conflict, "This person is no longer a member of the company."),
				StockOutcome.OrderNotFound => (StatusCodes.Status404NotFound, "That order does not exist."),
				StockOutcome.OrderStatus => (StatusCodes.Status409Conflict, "The order's status does not allow this."),
				StockOutcome.OrderChanged => (StatusCodes.Status409Conflict, "Someone else changed this order. Load it again."),
				StockOutcome.PricesChanged => (StatusCodes.Status409Conflict, "Prices have changed. Look at the new total and save again."),
				StockOutcome.ItemArchived => (StatusCodes.Status409Conflict, "An item of the order is archived."),
				_ => throw new InvalidOperationException($"No response for {outcome}."),
			};
			// Invalid is answered with the code every form reads.
			var code = outcome == StockOutcome.Invalid ? "ValidationFailed" : outcome.ToString();
			return errors == null ? Fail(status, code, message ?? text) : FailFields(status, code, message ?? text, errors);
		}
	}
}
