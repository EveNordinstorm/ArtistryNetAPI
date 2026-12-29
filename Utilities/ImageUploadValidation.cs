namespace ArtistryNetAPI.Utilities
{
    public static class ImageUploadValidation
    {
        public const int MaxImages = 5;
        public const long MaxFileSizeBytes = 10L * 1024 * 1024;

        private static readonly Dictionary<string, string> AllowedExtensionsToContentType =
            new(StringComparer.OrdinalIgnoreCase)
            {
                [".jpg"] = "image/jpeg",
                [".jpeg"] = "image/jpeg",
                [".png"] = "image/png",
                [".webp"] = "image/webp",
                [".gif"] = "image/gif",
            };

        /// <summary>
        /// Validates an incoming list of uploaded image files.
        /// Returns null when valid; otherwise a user-facing error message for a 400 response.
        /// </summary>
        public static string? Validate(IReadOnlyList<IFormFile>? files, bool requireAtLeastOne)
        {
            var count = files?.Count ?? 0;

            if (requireAtLeastOne && count == 0)
            {
                return "At least one image is required.";
            }

            if (count > MaxImages)
            {
                return $"A maximum of {MaxImages} images is allowed.";
            }

            if (files == null)
            {
                return null;
            }

            foreach (var file in files)
            {
                if (file.Length > MaxFileSizeBytes)
                {
                    return "Each image must be 10MB or smaller.";
                }

                var ext = Path.GetExtension(file.FileName);
                if (string.IsNullOrEmpty(ext) ||
                    !AllowedExtensionsToContentType.TryGetValue(ext, out var expectedContentType) ||
                    !string.Equals(file.ContentType, expectedContentType, StringComparison.OrdinalIgnoreCase))
                {
                    return "Only .jpg, .jpeg, .png, .webp or .gif images are allowed.";
                }
            }

            return null;
        }
    }
}
