using api_server.Medias;
using exs.commons.Json;

namespace api_server.Teams
{
	public class TeamDetailsPatchDto: InboundMediaAttachableDto
    {
		public required Optional<string?> IncidentName { get; set; }
        public required Optional<string?> Notes { get; set; }
    }
}
