// Copyright 2021-2024 SICK AG. All rights reserved.

using System;
using Sick.GenIStream;

namespace ExampleCommonCSharp
{
    public static class ExampleUtils
    {
        // Display a line of text, with a ":" appended, and wait for a line of
        // user input. Returns the user's response, trimmed of whitespace at
        // beginning and end.
        public static string PromptLine(string prompt, bool allowEmpty = true)
        {
            string response;
            do
            {
                Console.Write($"{prompt}: ");
                response = Console.ReadLine() ?? "";
                response = response.Trim();
            } while (response == "" && !allowEmpty);
            return response;
        }


        /// <summary>
        /// Prompt user for a uint value, providing alternative fallback value.
        /// </summary>
        public static uint PromptUInt(uint fallback, string promptTitle)
        {
            uint? result = null;
            while (result == null)
            {
                var line = PromptLine(promptTitle + $" ({fallback})");
                result = string.IsNullOrEmpty(line)
                    ? fallback
                    : ParseUIntOrNull(line);
            }
            return (uint)result;
        }

        /// <summary>
        /// Parse text argument to uint. Return null if non-parseable.
        /// </summary>
        public static uint? ParseUIntOrNull(string text)
        {
            uint number;
            return uint.TryParse(text.Trim(), out number) ? (uint?)number : null;
        }

        // Prompts for a CSV parameter file and imports it to the camera
        public static void ImportConfigurationFile(ICamera camera)
        {
            while (true)
            {
                string path = PromptLine("Path to CSV configuration file");
                ConfigurationResult result =
                    camera.ImportParametersFromFile(path);

                switch (result.Status)
                {
                    case ConfigurationStatus.OK:
                        return;
                    case ConfigurationStatus.WARNING:
                        // Status is warning if the configuration is missing
                        // parameters or has unknown parameters. Allowing
                        // incomplete configuration but not unknown parameters
                        // here.
                        if (result.HasMissing() || result.HasUnknown())
                        {
                            Console.WriteLine(result.Message);
                        }

                        if (!result.HasUnknown())
                        {
                            return;
                        }

                        break;
                    default:
                        Console.WriteLine(
                            $"Could not import file: {result.Message}");
                        break;
                }
            }
        }
    }
}
