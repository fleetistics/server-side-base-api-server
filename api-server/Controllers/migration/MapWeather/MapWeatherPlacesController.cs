using api_server.Controllers.Base;
using Microsoft.AspNetCore.Mvc;

namespace api_server.MapWeather
{
	/// <summary>
	/// The caller's saved places of the Weather Pro view (companyMapWeatherPlaces_plan.md). Every call needs the portal's bearer token and is scoped to the
	/// user and the company of that token; a place of somebody else is answered as 404, exactly like one that does not exist. No call reaches a provider.
	/// With the MapWeather:Enabled switch off every call answers 404 MapWeatherOff, like the other map weather endpoints.
	/// </summary>
	public class MapWeatherPlacesController(IMapWeatherPlaceService places, MapWeatherOptions options) : AuthAPIController
	{
		/// <summary>The caller's places, sorted by name ignoring case. Never cached.</summary>
		[HttpGet("/api/map-weather/places")]
		[ProducesResponseType(typeof(List<MapWeatherPlaceDto>), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		public async Task<IActionResult> List(CancellationToken cancellationToken)
		{
			if (!options.Enabled) return weatherOff();
			Response.Headers.CacheControl = "no-store";
			return Ok(await places.ListAsync(UserId, CompanyId, cancellationToken));
		}

		/// <summary>
		/// Save a place. 201 with the place. 400 PlaceInvalid (a name that is empty or over 60 characters, a missing or out-of-range coordinate or zoom);
		/// 409 PlaceNameTaken (same name, ignoring case and surrounding spaces); 409 PlaceLimitReached at 20 places.
		/// </summary>
		[HttpPost("/api/map-weather/places")]
		[ProducesResponseType(typeof(MapWeatherPlaceDto), StatusCodes.Status201Created)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> Create([FromBody] MapWeatherPlaceCreateRequest? request, CancellationToken cancellationToken)
		{
			if (!options.Enabled) return weatherOff();
			if (request == null) return Fail(StatusCodes.Status400BadRequest, "PlaceInvalid", "Send the name and the position of the place.");
			var result = await places.CreateAsync(UserId, CompanyId, request, cancellationToken);
			return result.Outcome == MapWeatherPlaceOutcome.Done ? Created($"/api/map-weather/places/{result.Value!.Id}", result.Value) : failure(result);
		}

		/// <summary>Rename a place (only the name changes). 200 with the place; 400 PlaceInvalid; 404 PlaceNotFound (also for another person's place); 409 PlaceNameTaken.</summary>
		[HttpPut("/api/map-weather/places/{id:int}")]
		[ProducesResponseType(typeof(MapWeatherPlaceDto), StatusCodes.Status200OK)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
		public async Task<IActionResult> Rename([FromRoute] int id, [FromBody] MapWeatherPlaceRenameRequest? request, CancellationToken cancellationToken)
		{
			if (!options.Enabled) return weatherOff();
			if (request == null) return Fail(StatusCodes.Status400BadRequest, "PlaceInvalid", "Send the new name.");
			var result = await places.RenameAsync(UserId, CompanyId, id, request, cancellationToken);
			return result.Outcome == MapWeatherPlaceOutcome.Done ? Ok(result.Value) : failure(result);
		}

		/// <summary>Delete a place. 204; 404 PlaceNotFound when it does not exist or is somebody else's.</summary>
		[HttpDelete("/api/map-weather/places/{id:int}")]
		[ProducesResponseType(StatusCodes.Status204NoContent)]
		[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
		public async Task<IActionResult> Delete([FromRoute] int id, CancellationToken cancellationToken)
		{
			if (!options.Enabled) return weatherOff();
			var outcome = await places.DeleteAsync(UserId, CompanyId, id, cancellationToken);
			return outcome == MapWeatherPlaceOutcome.Done ? NoContent() : failure(new MapWeatherPlaceResult(outcome));
		}

		private ObjectResult failure(MapWeatherPlaceResult result) => result.Outcome switch
		{
			MapWeatherPlaceOutcome.Invalid => Fail(StatusCodes.Status400BadRequest, "PlaceInvalid", result.Detail ?? "The place is not valid."),
			MapWeatherPlaceOutcome.NameTaken => Fail(StatusCodes.Status409Conflict, "PlaceNameTaken", "You already have a place with that name."),
			MapWeatherPlaceOutcome.LimitReached => Fail(StatusCodes.Status409Conflict, "PlaceLimitReached", $"You can save up to {db_model.MapWeather.MapWeatherPlaceLimits.MaxPlacesPerUser} places. Delete one first."),
			_ => Fail(StatusCodes.Status404NotFound, "PlaceNotFound", "There is no such place."),
		};

		private ObjectResult weatherOff() => Fail(StatusCodes.Status404NotFound, "MapWeatherOff", "Weather is not available.");
	}
}
