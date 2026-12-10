using System;
using System.Collections.Generic;
using System.Data.Common;
using System.Linq;

namespace ConnStringDoctor
{
    /// <summary>
    /// Specifies the redaction mode for sensitive values in connection strings.
    /// </summary>
    public enum RedactionMode
    {
        /// <summary>
        /// Completely masks the value with the specified mask string.
        /// </summary>
        Full,

        /// <summary>
        /// Partially masks the value, keeping the first 2 and last 2 characters visible.
        /// For example: "password123" becomes "pa****rd"
        /// </summary>
        Partial
    }

    /// <summary>
    /// Options that control how redaction is performed.
    /// </summary>
    public sealed class RedactionOptions
    {
        /// <summary>
        /// The mask string used when <see cref="RedactionMode.Full"/> is selected.
        /// Defaults to "****".
        /// </summary>
        public string Mask { get; set; } = "****";

        /// <summary>
        /// When true, full redaction repeats the mask character to preserve the original value length,
        /// and partial redaction masks the middle characters while preserving the first 2 and last 2.
        /// </summary>
        public bool KeepLength { get; set; } = false;

        /// <summary>
        /// Collection of key names that are considered sensitive. Keys are compared after removing spaces
        /// and underscores, case-insensitively, against the whole normalised name. Keys whose normalised
        /// name ends with "password", "pwd", "secret", "token" or "key" are always considered sensitive.
        /// </summary>
        public IReadOnlyCollection<string> SensitiveKeyPatterns { get; set; } = new List<string>
        {
            "Password",
            "Pwd",
            "Passwd",
            "User Id",
            "UserID",
            "User",
            "Token",
            "AccessToken",
            "Secret",
            "Key",
            "AccountKey",
            "SharedAccessKey",
            "AccessKey",
            "ApiKey",
            "ClientSecret"
        };
    }

    /// <summary>
    /// Provides utilities for redacting sensitive information from database connection strings.
    /// </summary>
    public static class ConnectionStringRedactor
    {
        // Default options – used by the original overloads to preserve backward compatibility.
        private static readonly RedactionOptions DefaultOptions = new RedactionOptions();

        // Normalised key suffixes that mark a key as sensitive regardless of SensitiveKeyPatterns.
        private static readonly string[] SecretKeySuffixes = ["password", "pwd", "secret", "token", "key"];

        // Normalised names of keys that identify the user and are kept by RedactKeepUser.
        private static readonly string[] UserNameKeys = ["user", "userid"];

        /// <summary>
        /// Redacts all secret values in the supplied connection string.
        /// </summary>
        /// <param name="connectionString">The original connection string.</param>
        /// <param name="mode">The redaction mode to use.</param>
        /// <param name="mask">The mask to use when mode is Full.</param>
        /// <returns>The redacted connection string.</returns>
        public static string Redact(string connectionString, RedactionMode mode = RedactionMode.Full, string mask = "****")
        {
            ArgumentException.ThrowIfNullOrEmpty(connectionString);
            ArgumentException.ThrowIfNullOrEmpty(mask);
            // Preserve the original API surface while delegating to the options‑based implementation.
            var options = new RedactionOptions { Mask = mask };
            return Redact(connectionString, options, mode);
        }

        /// <summary>
        /// Redacts all secret values in the supplied connection string using the supplied options.
        /// </summary>
        /// <param name="connectionString">The original connection string.</param>
        /// <param name="options">Redaction options that control masking and key detection.</param>
        /// <param name="mode">The redaction mode to use.</param>
        /// <returns>The redacted connection string.</returns>
        public static string Redact(string connectionString, RedactionOptions options, RedactionMode mode = RedactionMode.Full)
        {
            ArgumentException.ThrowIfNullOrEmpty(connectionString);
            ArgumentNullException.ThrowIfNull(options);
            if (string.IsNullOrWhiteSpace(connectionString))
                return connectionString;
            if (string.IsNullOrWhiteSpace(options.Mask))
                throw new ArgumentException("Mask cannot be null or whitespace.", nameof(options.Mask));

            try
            {
                var builder = new DbConnectionStringBuilder
                {
                    ConnectionString = connectionString
                };

                foreach (string key in builder.Keys.Cast<string>())
                {
                    if (IsSecretKey(key, options))
                    {
                        var value = builder[key]?.ToString();
                        builder[key] = RedactValue(value, mode, options);
                    }
                }

                return builder.ConnectionString;
            }
            catch (ArgumentException)
            {
                // The strict parser rejected the input; fall back to a tolerant pass that never returns the original text.
                return RedactTolerant(
                    connectionString,
                    key => IsSecretKey(key, options),
                    value => RedactValue(value, mode, options),
                    options.Mask);
            }
        }

        /// <summary>
        /// Redacts all secret values in the supplied connection string and returns them as a dictionary.
        /// </summary>
        /// <param name="connectionString">The original connection string.</param>
        /// <param name="mode">The redaction mode to use.</param>
        /// <param name="mask">The mask to use when mode is Full.</param>
        /// <returns>A dictionary of keyword-&gt;value with sensitive values redacted.</returns>
        public static IReadOnlyDictionary<string, string> RedactToDictionary(string connectionString, RedactionMode mode = RedactionMode.Full, string mask = "****")
        {
            ArgumentException.ThrowIfNullOrEmpty(connectionString);
            ArgumentException.ThrowIfNullOrEmpty(mask);
            var options = new RedactionOptions { Mask = mask };
            return RedactToDictionary(connectionString, options, mode);
        }

        /// <summary>
        /// Redacts all secret values in the supplied connection string and returns them as a dictionary,
        /// using the supplied options.
        /// </summary>
        /// <param name="connectionString">The original connection string.</param>
        /// <param name="options">Redaction options that control masking and key detection.</param>
        /// <param name="mode">The redaction mode to use.</param>
        /// <returns>A dictionary of keyword-&gt;value with sensitive values redacted.</returns>
        public static IReadOnlyDictionary<string, string> RedactToDictionary(string connectionString, RedactionOptions options, RedactionMode mode = RedactionMode.Full)
        {
            ArgumentException.ThrowIfNullOrEmpty(connectionString);
            ArgumentNullException.ThrowIfNull(options);
            var result = new Dictionary<string, string>();
            if (string.IsNullOrWhiteSpace(connectionString))
                return result;

            try
            {
                var builder = new DbConnectionStringBuilder
                {
                    ConnectionString = connectionString
                };

                foreach (string key in builder.Keys.Cast<string>())
                {
                    var value = builder[key]?.ToString();
                    if (IsSecretKey(key, options))
                    {
                        result[key] = RedactValue(value, mode, options);
                    }
                    else
                    {
                        result[key] = value ?? string.Empty;
                    }
                }
            }
            catch (ArgumentException)
            {
                // If parsing fails, return empty dictionary.
            }
            return result;
        }

        /// <summary>
        /// Redacts only the password value in the supplied connection string.
        /// </summary>
        /// <param name="connectionString">The original connection string.</param>
        /// <returns>The connection string with the password redacted.</returns>
        public static string RedactKeepUser(string connectionString)
        {
            ArgumentException.ThrowIfNullOrEmpty(connectionString);

            try
            {
                var builder = new DbConnectionStringBuilder
                {
                    ConnectionString = connectionString
                };

                foreach (string key in builder.Keys.Cast<string>())
                {
                    if (IsKeepUserSecretKey(key))
                    {
                        builder[key] = "***";
                    }
                }

                return builder.ConnectionString;
            }
            catch (ArgumentException)
            {
                return RedactTolerant(connectionString, IsKeepUserSecretKey, _ => "***", "***");
            }
        }

        /// <summary>
        /// Checks whether the supplied connection string contains any secret keys.
        /// </summary>
        /// <param name="connectionString">The connection string to inspect.</param>
        /// <returns>True if any secret key is present; otherwise, false.</returns>
        public static bool ContainsSecrets(string connectionString)
        {
            return ContainsSecrets(connectionString, DefaultOptions);
        }

        /// <summary>
        /// Checks whether the supplied connection string contains any secret keys,
        /// using the supplied options.
        /// </summary>
        /// <param name="connectionString">The connection string to inspect.</param>
        /// <param name="options">Redaction options that control which keys are considered secret.</param>
        /// <returns>True if any secret key is present; otherwise, false.</returns>
        public static bool ContainsSecrets(string connectionString, RedactionOptions options)
        {
            if (string.IsNullOrWhiteSpace(connectionString))
                return false;

            try
            {
                var builder = new DbConnectionStringBuilder
                {
                    ConnectionString = connectionString
                };

                foreach (string key in builder.Keys.Cast<string>())
                {
                    if (IsSecretKey(key, options))
                        return true;
                }

                return false;
            }
            catch (ArgumentException)
            {
                // The strict parser rejected the input; the tolerant pass still reports any sensitive key it can see.
                return ContainsSecretKeyTolerant(connectionString, key => IsSecretKey(key, options));
            }
        }

        /// <summary>
        /// Determines whether the specified key is considered a secret key, using the supplied options.
        /// Matching ignores case, spaces and underscores and compares whole names; suffix rules also apply.
        /// </summary>
        private static bool IsSecretKey(string key, RedactionOptions options)
        {
            string normalised = NormalizeKey(key);
            if (SecretKeySuffixes.Any(suffix => normalised.EndsWith(suffix, StringComparison.Ordinal)))
                return true;

            return options.SensitiveKeyPatterns.Any(pattern => NormalizeKey(pattern) == normalised);
        }

        /// <summary>
        /// Determines whether a key is masked by <see cref="RedactKeepUser"/>: any sensitive key except user-name keys.
        /// </summary>
        private static bool IsKeepUserSecretKey(string key)
        {
            return IsSecretKey(key, DefaultOptions) && !UserNameKeys.Contains(NormalizeKey(key));
        }

        /// <summary>
        /// Normalises a key for comparison: removes spaces and underscores and lower-cases it.
        /// </summary>
        private static string NormalizeKey(string key)
        {
            return new string(key.Where(c => c != ' ' && c != '_').ToArray()).ToLowerInvariant();
        }

        /// <summary>
        /// Redacts a connection string without relying on the strict parser. Segments are split with
        /// <see cref="ConnectionStringTokenizer.Split"/>; the value of every sensitive key is replaced,
        /// and segments without '=' are kept only when they contain no '='. If the tolerant pass itself
        /// fails, only the mask is returned.
        /// </summary>
        private static string RedactTolerant(string connectionString, Func<string, bool> isSensitiveKey, Func<string, string> maskValue, string mask)
        {
            try
            {
                var parts = new List<string>();
                foreach (string segment in ConnectionStringTokenizer.Split(connectionString))
                {
                    var (key, value) = ConnectionStringTokenizer.SplitPair(segment);
                    if (key is null || value is null)
                    {
                        if (!segment.Contains('='))
                            parts.Add(segment);
                        continue;
                    }

                    parts.Add(isSensitiveKey(key) ? $"{key}={maskValue(value)}" : segment);
                }

                return string.Join(";", parts);
            }
            catch (ArgumentException)
            {
                return mask;
            }
        }

        /// <summary>
        /// Tolerant counterpart of the strict key check: true when any segment has a sensitive key.
        /// </summary>
        private static bool ContainsSecretKeyTolerant(string connectionString, Func<string, bool> isSensitiveKey)
        {
            foreach (string segment in ConnectionStringTokenizer.Split(connectionString))
            {
                var (key, _) = ConnectionStringTokenizer.SplitPair(segment);
                if (key is not null && isSensitiveKey(key))
                    return true;
            }

            return false;
        }

        /// <summary>
        /// Redacts a single value according to the specified mode and options.
        /// </summary>
        private static string RedactValue(string value, RedactionMode mode, RedactionOptions options)
        {
            if (string.IsNullOrEmpty(value))
                return value;

            return mode switch
            {
                RedactionMode.Full => options.KeepLength
                    ? new string(options.Mask[0], value.Length)
                    : options.Mask,
                RedactionMode.Partial => ApplyPartialRedaction(value, options),
                _ => options.Mask
            };
        }

        /// <summary>
        /// Applies partial redaction to a value, keeping first 2 and last 2 characters visible.
        /// </summary>
        /// <param name="value">The value to redact.</param>
        /// <param name="options">The redaction options to apply.</param>
        /// <returns>The partially redacted value.</returns>
        private static string ApplyPartialRedaction(string value, RedactionOptions options)
        {
            if (string.IsNullOrEmpty(value) || value.Length <= 4)
                return options.KeepLength
                    ? new string(options.Mask[0], value.Length)
                    : options.Mask;

            var first2 = value[..2];
            var last2 = value[^2..];
            var mask = options.KeepLength
                ? new string(options.Mask[0], value.Length - 4)
                : options.Mask;
            return $"{first2}{mask}{last2}";
        }
    }
}
