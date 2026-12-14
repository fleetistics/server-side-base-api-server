using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace api_server.MapIcons
{
	/// <summary>What <see cref="ISvgIconSanitizer.Sanitize"/> found and produced.</summary>
	/// <param name="IsValid">False when the file must be rejected; then <see cref="Content"/> is empty.</param>
	/// <param name="Content">The cleaned SVG, re-serialized from the checked tree. This, never the uploaded bytes, is what gets stored.</param>
	/// <param name="FileKey">SHA-256 of <see cref="Content"/> as lower-case hex plus <c>.svg</c>: the name the file is stored under.</param>
	/// <param name="Errors">Why the file was rejected. Empty when valid.</param>
	/// <param name="Removed">What the cleaner took out of an otherwise valid file (scripts, event handlers, external references, foreign markup). Shown to the uploader and written to the change log.</param>
	/// <param name="HasRasterImage">The icon embeds a raster picture (a <c>data:image/...</c> <c>image</c>), so it does not scale like a vector icon.</param>
	public sealed record SvgSanitizeResult(
		bool IsValid,
		byte[] Content,
		string FileKey,
		IReadOnlyList<string> Errors,
		IReadOnlyList<string> Removed,
		bool HasRasterImage);

	/// <summary>Checks an uploaded SVG icon and rewrites it into a form that is safe to serve and draw (companyMapIcons_spec.md section 7.3).</summary>
	public interface ISvgIconSanitizer
	{
		SvgSanitizeResult Sanitize(byte[] svg);
	}

	/// <summary>
	/// An SVG can carry script, event handlers and external references, so a file is never stored as received: it is parsed, checked
	/// against an allow list of elements and attributes, and written out again from the checked tree.
	/// <list type="bullet">
	/// <item>XML is read with DTDs prohibited and no resolver, so there is no entity expansion and no external entity.</item>
	/// <item>The root must be <c>svg</c> with width and height 65 and a roughly square <c>viewBox</c> (the supplied pack mostly uses <c>0 0 51.75 51.749998</c>).</item>
	/// <item>Only allow-listed elements and attributes pass. Anything else is an error, except a short list of dangerous or foreign things
	/// that are removed and reported (scripts, event handlers, links, animation, other namespaces, external hrefs).</item>
	/// <item>An <c>image</c> is allowed only with an embedded PNG, JPEG or WebP data URI whose bytes match its type.</item>
	/// <item><c>url(...)</c> may only point to an id in the same file.</item>
	/// </list>
	/// The result is deterministic: the same input always gives the same bytes, and sanitizing the output again changes nothing.
	/// </summary>
	public sealed class SvgIconSanitizer : ISvgIconSanitizer
	{
		/// <summary>Largest SVG accepted (the supplied pack's largest is 741 KB).</summary>
		public const int MaxBytes = 1024 * 1024;
		/// <summary>The size every icon declares, in its <c>width</c> and <c>height</c>.</summary>
		public const double IconSize = 65;

		private const int MaxDepth = 100;
		private const int MaxElements = 50_000;
		private const int MaxAttributeLength = 2_000;

		/// <summary>Attributes that hold geometry and can legitimately be long; the file size limit bounds them.</summary>
		private static readonly HashSet<string> LongAttributes = new(StringComparer.Ordinal) { "d", "points", "values" };
		private const int MaxTextLength = 500;

		private static readonly XNamespace Svg = "http://www.w3.org/2000/svg";
		private static readonly XNamespace XLink = "http://www.w3.org/1999/xlink";

		private static readonly HashSet<string> AllowedElements = new(StringComparer.Ordinal)
		{
			"svg", "g", "path", "circle", "ellipse", "rect", "line", "polyline", "polygon", "text", "defs",
			"linearGradient", "radialGradient", "stop", "clipPath", "mask", "filter", "feColorMatrix", "image", "title", "desc", "use",
		};

		/// <summary>Removed with a note instead of rejecting the file: they are what a design tool or an attacker adds, never part of the picture.</summary>
		private static readonly HashSet<string> RemovedElements = new(StringComparer.Ordinal)
		{
			"script", "foreignObject", "style", "a", "animate", "animateTransform", "animateMotion", "set", "iframe", "object", "embed", "audio", "video",
		};

		private static readonly HashSet<string> AllowedAttributes = new(StringComparer.Ordinal)
		{
			"d", "fill", "fill-opacity", "fill-rule", "clip-rule", "opacity", "transform", "points", "cx", "cy", "r", "rx", "ry",
			"x", "y", "width", "height", "x1", "y1", "x2", "y2", "fx", "fy", "offset", "stop-color", "stop-opacity",
			"gradientUnits", "gradientTransform", "spreadMethod", "clip-path", "clipPathUnits", "mask", "maskUnits", "maskContentUnits",
			"stroke", "filter", "color-interpolation-filters", "values", "id", "class", "viewBox", "preserveAspectRatio", "version", "zoomAndPan",
			"text-anchor", "font-family", "font-size", "font-weight", "font-style", "style",
		};

		/// <summary>The properties a <c>style</c> attribute may set: the presentation attributes above.</summary>
		private static readonly HashSet<string> AllowedStyleProperties = new(StringComparer.Ordinal)
		{
			"fill", "fill-opacity", "fill-rule", "clip-rule", "opacity", "stop-color", "stop-opacity", "clip-path", "mask", "filter",
			"text-anchor", "font-family", "font-size", "font-weight", "font-style",
		};

		private static readonly Regex LocalUrl = new(@"^url\(\s*#[\w.:-]+\s*\)$", RegexOptions.Compiled | RegexOptions.CultureInvariant);
		private static readonly Regex LocalFragment = new(@"^#[\w.:-]+$", RegexOptions.Compiled | RegexOptions.CultureInvariant);
		private static readonly Regex DataImage = new(@"^data:image/(png|jpeg|webp);base64,(?<data>[A-Za-z0-9+/=\s]+)$", RegexOptions.Compiled | RegexOptions.CultureInvariant);

		public SvgSanitizeResult Sanitize(byte[] svg)
		{
			var context = new Context();

			if (svg == null || svg.Length == 0)
			{
				return Fail(context, "The file is empty.");
			}
			if (svg.Length > MaxBytes)
			{
				return Fail(context, $"The file is {svg.Length} bytes; the limit is {MaxBytes}.");
			}

			XDocument document;
			try
			{
				var settings = new XmlReaderSettings
				{
					// No DOCTYPE at all: that closes entity expansion (billion laughs) and external entities (XXE) in one switch.
					DtdProcessing = DtdProcessing.Prohibit,
					XmlResolver = null,
					MaxCharactersInDocument = 8_000_000,
					IgnoreComments = true,
					IgnoreProcessingInstructions = true,
					CheckCharacters = true,
				};
				using var stream = new MemoryStream(svg);
				using var reader = XmlReader.Create(stream, settings);
				document = XDocument.Load(reader, LoadOptions.None);
			}
			catch (XmlException exception)
			{
				return Fail(context, "The file is not acceptable XML: " + exception.Message);
			}

			var root = document.Root;
			if (root == null || root.Name != Svg + "svg")
			{
				return Fail(context, "The root element must be an <svg> in the SVG namespace.");
			}

			CheckRootSize(root, context);

			var cleaned = Clean(root, 0, context);
			if (context.Errors.Count > 0 || cleaned == null)
			{
				return Fail(context, null);
			}

			// The declaration is written only when something uses it, so a file without images has no xlink noise.
			if (context.UsesXLink)
			{
				cleaned.SetAttributeValue(XNamespace.Xmlns + "xlink", XLink.NamespaceName);
			}

			byte[] content;
			using (var output = new MemoryStream())
			{
				var writerSettings = new XmlWriterSettings
				{
					Encoding = new UTF8Encoding(false),
					OmitXmlDeclaration = true,
					Indent = false,
					NewLineHandling = NewLineHandling.None,
				};
				using (var writer = XmlWriter.Create(output, writerSettings))
				{
					new XDocument(cleaned).Save(writer);
				}
				content = output.ToArray();
			}

			if (content.Length > MaxBytes)
			{
				return Fail(context, $"The cleaned file is {content.Length} bytes; the limit is {MaxBytes}.");
			}

			var key = Convert.ToHexString(SHA256.HashData(content)).ToLowerInvariant() + ".svg";
			return new SvgSanitizeResult(true, content, key, [], context.Removed, context.HasRasterImage);
		}

		// ---- the root: the size every icon must have ----

		private static void CheckRootSize(XElement root, Context context)
		{
			foreach (var name in new[] { "width", "height" })
			{
				var attribute = root.Attribute(name);
				if (attribute == null || !TryNumber(attribute.Value.Trim().Replace("px", "", StringComparison.Ordinal), out var value) || value != IconSize)
				{
					context.Errors.Add($"The <svg> must have {name}=\"65\".");
				}
			}

			var viewBox = root.Attribute("viewBox")?.Value;
			var parts = viewBox?.Split([' ', ',', '\t', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries);
			if (parts == null || parts.Length != 4 || parts.Any(p => !TryNumber(p, out _)))
			{
				context.Errors.Add("The <svg> must have a viewBox of four numbers.");
				return;
			}
			var numbers = parts.Select(p => double.Parse(p, CultureInfo.InvariantCulture)).ToArray();
			var width = numbers[2];
			var height = numbers[3];
			// "Roughly square": the pack's 51.75 by 51.749998 is a rounding difference, not a shape.
			if (width <= 0 || height <= 0 || Math.Abs(width - height) / Math.Max(width, height) > 0.01)
			{
				context.Errors.Add("The viewBox must be square (width and height positive and within 1% of each other).");
			}
		}

		private static bool TryNumber(string text, out double value) =>
			double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value) && double.IsFinite(value);

		// ---- the tree ----

		/// <summary>Returns a cleaned copy of the element, or null when the element (with its subtree) is dropped or the file is already rejected.</summary>
		private static XElement? Clean(XElement source, int depth, Context context)
		{
			if (depth > MaxDepth)
			{
				context.Errors.Add($"The elements are nested more than {MaxDepth} levels deep.");
				return null;
			}

			var local = source.Name.LocalName;
			if (source.Name.Namespace != Svg)
			{
				context.Removed.Add($"element <{source.Name}> (not SVG)");
				return null;
			}
			if (RemovedElements.Contains(local))
			{
				context.Removed.Add($"element <{local}>");
				return null;
			}
			if (!AllowedElements.Contains(local))
			{
				context.Errors.Add($"The element <{local}> is not allowed.");
				return null;
			}
			if (++context.ElementCount > MaxElements)
			{
				context.Errors.Add($"There are more than {MaxElements} elements.");
				return null;
			}

			var result = new XElement(Svg + local);

			foreach (var attribute in source.Attributes())
			{
				if (attribute.IsNamespaceDeclaration)
				{
					// Namespaces are rebuilt from what is actually used; foreign declarations die with the foreign markup that needed them.
					continue;
				}
				CleanAttribute(local, attribute, result, context);
			}

			foreach (var node in source.Nodes())
			{
				switch (node)
				{
					case XElement child:
						var cleanedChild = Clean(child, depth + 1, context);
						if (cleanedChild != null)
						{
							result.Add(cleanedChild);
						}
						break;
					case XText text:
						if (string.IsNullOrWhiteSpace(text.Value))
						{
							break;
						}
						if (local is "text" or "title" or "desc")
						{
							if (text.Value.Length > MaxTextLength)
							{
								context.Errors.Add($"The text in <{local}> is longer than {MaxTextLength} characters.");
								break;
							}
							result.Add(new XText(text.Value));
						}
						else
						{
							context.Errors.Add($"Text is not allowed inside <{local}>.");
						}
						break;
				}
			}

			return result;
		}

		private static void CleanAttribute(string element, XAttribute attribute, XElement target, Context context)
		{
			var name = attribute.Name;
			var local = name.LocalName;
			var value = attribute.Value;

			// Event handlers, whatever namespace they sit in.
			if (local.StartsWith("on", StringComparison.OrdinalIgnoreCase))
			{
				context.Removed.Add($"attribute {local} on <{element}> (event handler)");
				return;
			}

			if (name.Namespace == XLink && local == "href" || name.Namespace == XNamespace.None && local == "href")
			{
				CleanHref(element, name, value, target, context);
				return;
			}

			if (name == XNamespace.Xml + "space" && value is "preserve" or "default")
			{
				target.Add(new XAttribute(name, value));
				return;
			}

			if (name.Namespace != XNamespace.None)
			{
				context.Removed.Add($"attribute {name} on <{element}> (not SVG)");
				return;
			}

			if (!AllowedAttributes.Contains(local) && !local.StartsWith("stroke-", StringComparison.Ordinal))
			{
				context.Errors.Add($"The attribute {local} on <{element}> is not allowed.");
				return;
			}
			if (local == "values" && element != "feColorMatrix")
			{
				context.Errors.Add($"The attribute values is only allowed on <feColorMatrix>, not on <{element}>.");
				return;
			}
			if (value.Length > MaxAttributeLength && !LongAttributes.Contains(local))
			{
				context.Errors.Add($"The attribute {local} on <{element}> is longer than {MaxAttributeLength} characters.");
				return;
			}

			if (local == "style")
			{
				var style = CleanStyle(element, value, context);
				if (style != null)
				{
					target.Add(new XAttribute(name, style));
				}
				return;
			}

			if (!CheckValue(element, local, value, context))
			{
				return;
			}
			target.Add(new XAttribute(name, value));
		}

		/// <summary>No script, no expression, and <c>url(...)</c> only to an id in this file.</summary>
		private static bool CheckValue(string element, string attribute, string value, Context context)
		{
			if (value.Contains("javascript:", StringComparison.OrdinalIgnoreCase) || value.Contains("expression(", StringComparison.OrdinalIgnoreCase))
			{
				context.Errors.Add($"The attribute {attribute} on <{element}> contains script.");
				return false;
			}
			if (value.Contains("url(", StringComparison.OrdinalIgnoreCase) && !LocalUrl.IsMatch(value.Trim()))
			{
				context.Errors.Add($"The attribute {attribute} on <{element}> refers outside the file ({Shorten(value)}).");
				return false;
			}
			if (attribute == "filter" && !LocalUrl.IsMatch(value.Trim()))
			{
				context.Errors.Add($"The attribute filter on <{element}> must be url(#id).");
				return false;
			}
			return true;
		}

		private static string? CleanStyle(string element, string value, Context context)
		{
			var declarations = new List<string>();
			foreach (var part in value.Split(';', StringSplitOptions.RemoveEmptyEntries))
			{
				var colon = part.IndexOf(':');
				if (colon <= 0)
				{
					context.Errors.Add($"The style on <{element}> is not a list of property: value pairs.");
					return null;
				}
				var property = part[..colon].Trim();
				var propertyValue = part[(colon + 1)..].Trim();
				if (!AllowedStyleProperties.Contains(property) && !property.StartsWith("stroke-", StringComparison.Ordinal) && property != "stroke")
				{
					context.Errors.Add($"The style property {property} on <{element}> is not allowed.");
					return null;
				}
				if (propertyValue.Contains('@') || propertyValue.Contains('\\') || propertyValue.Contains("/*", StringComparison.Ordinal)
					|| !CheckValue(element, "style", propertyValue, context))
				{
					if (context.Errors.Count == 0)
					{
						context.Errors.Add($"The style on <{element}> has a value that is not allowed.");
					}
					return null;
				}
				declarations.Add($"{property}:{propertyValue}");
			}
			return declarations.Count == 0 ? null : string.Join(';', declarations);
		}

		private static void CleanHref(string element, XName name, string value, XElement target, Context context)
		{
			var trimmed = value.Trim();

			if (element == "image")
			{
				if (!IsEmbeddedRaster(trimmed))
				{
					context.Errors.Add("An <image> may only embed a PNG, JPEG or WebP as a base64 data URI.");
					return;
				}
				context.HasRasterImage = true;
				AddHref(target, name, trimmed, context);
				return;
			}

			if (LocalFragment.IsMatch(trimmed))
			{
				AddHref(target, name, trimmed, context);
				return;
			}

			// Anything else (a web address, a file, a script, a data URI on a non-image) is an outside reference.
			context.Removed.Add($"attribute {name.LocalName} on <{element}> (outside reference {Shorten(trimmed)})");
		}

		private static void AddHref(XElement target, XName name, string value, Context context)
		{
			if (name.Namespace == XLink)
			{
				context.UsesXLink = true;
			}
			target.Add(new XAttribute(name, value));
		}

		/// <summary>A data URI of a real PNG, JPEG or WebP: the declared type must match the first bytes of the decoded data.</summary>
		private static bool IsEmbeddedRaster(string value)
		{
			var match = DataImage.Match(value);
			if (!match.Success)
			{
				return false;
			}

			var base64 = new string(match.Groups["data"].Value.Where(c => !char.IsWhiteSpace(c)).ToArray());
			var buffer = new byte[base64.Length / 4 * 3 + 3];
			if (!Convert.TryFromBase64String(base64, buffer, out var written) || written < 12)
			{
				return false;
			}

			return match.Groups[1].Value switch
			{
				"png" => buffer.AsSpan(0, 8).SequenceEqual(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }),
				"jpeg" => buffer[0] == 0xFF && buffer[1] == 0xD8 && buffer[2] == 0xFF,
				"webp" => buffer.AsSpan(0, 4).SequenceEqual("RIFF"u8) && buffer.AsSpan(8, 4).SequenceEqual("WEBP"u8),
				_ => false,
			};
		}

		private static string Shorten(string value) => value.Length <= 60 ? value : value[..60] + "...";

		private static SvgSanitizeResult Fail(Context context, string? error)
		{
			if (error != null)
			{
				context.Errors.Add(error);
			}
			return new SvgSanitizeResult(false, [], "", context.Errors, context.Removed, context.HasRasterImage);
		}

		private sealed class Context
		{
			public List<string> Errors { get; } = [];
			public List<string> Removed { get; } = [];
			public int ElementCount { get; set; }
			public bool UsesXLink { get; set; }
			public bool HasRasterImage { get; set; }
		}
	}
}
