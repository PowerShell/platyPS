// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Management.Automation;
using System.Management.Automation.Language;
using System.Text;
using System.Xml;

using Microsoft.PowerShell.PlatyPS.Model;
using Microsoft.PowerShell.PlatyPS.YamlWriter;

namespace Microsoft.PowerShell.PlatyPS
{
    internal class TransformMaml : TransformBase
    {
        public TransformMaml(TransformSettings settings) : base(settings)
        {
        }

        internal override Collection<CommandHelp> Transform(string[] mamlFileNames)
        {
            Collection<CommandHelp> cmdHelp = new();

            foreach (var file in mamlFileNames)
            {
                if (!File.Exists(file))
                {
                    throw new FileNotFoundException(file, file);
                }

                foreach (var command in ReadMaml(file))
                {
                    cmdHelp.Add(command);
                }
            }

            return cmdHelp;
        }

        private Collection<CommandHelp> ReadMaml(string mamlFile)
        {
            Collection<CommandHelp> commandHelps = new();

            var mamlFileInfo = new FileInfo(mamlFile);
            string moduleName = mamlFileInfo.Name.Remove(mamlFileInfo.Name.Length - Constants.MamlFileExtensionSuffix.Length);
            if (moduleName.EndsWith(".dll", true, CultureInfo.InvariantCulture))
            {
                moduleName = moduleName.Remove(moduleName.Length - 4);
            }

            using StreamReader stream = new(mamlFile);

            XmlReaderSettings settings = new();

            using XmlReader reader = XmlReader.Create(stream, settings);

            if (reader.MoveToContent() != XmlNodeType.Element)
            {
                throw new InvalidOperationException(reader.NodeType.ToString() + "is invalid XmlNode");
            }

            while (reader.ReadToFollowing(Constants.MamlCommandCommandTag))
            {
                var cmdHelp = ReadCommand(moduleName, reader.ReadSubtree());

                if (cmdHelp is not null)
                {
                    cmdHelp.ModuleName = moduleName;
                    // Fix up some metadata from the help object
                    if (cmdHelp.Metadata is not null)
                    {
                        cmdHelp.Metadata["external help file"] = mamlFileInfo.Name;
                        var link = cmdHelp.RelatedLinks.Where(rl => string.Compare(rl.LinkText, "Online Version:", true) == 0);
                        if (link is not null && link.Count() > 0)
                        {
                            cmdHelp.Metadata["HelpUri"] = link.First<Links>().Uri;
                        }
                    }

                    commandHelps.Add(cmdHelp);
                }
            }

            return commandHelps;
        }

        private CommandHelp? ReadCommand(string moduleName, XmlReader reader)
        {
            CommandHelp cmdHelp;

            if (reader.ReadToFollowing(Constants.MamlCommandNameTag))
            {
                cmdHelp = new(reader.ReadElementContentAsString(), moduleName, Settings.Locale);
                cmdHelp.Synopsis = ReadSynopsis(reader) ?? string.Empty;
                cmdHelp.Description = ReadDescription(reader);
                cmdHelp.AddSyntaxItemRange(ReadSyntaxItems(reader));
                cmdHelp.AddParameterRange(ReadParameters(reader, cmdHelp.Syntax.Count));
                cmdHelp.Inputs.AddRange(ReadInput(reader));
                cmdHelp.Outputs.AddRange(ReadOutput(reader));
                cmdHelp.Notes = ReadNotes(reader);
                cmdHelp.AddExampleItemRange(ReadExamples(reader));
                cmdHelp.AddRelatedLinksRange(ReadRelatedLinks(reader));
                cmdHelp.ModuleGuid = Settings.ModuleGuid;
                // In maml, a parameter which does not have the common parameters, which actually have a parameter named "NoCommonParameter".
                // We can use that to set cmdlet binding.
                cmdHelp.HasCmdletBinding = ! cmdHelp.Parameters.Any(p => string.Compare(p.Name, MAML.Constants.NoCommonParameter, true) == 0);
                // remove the parameter which is not a parameter.
                if (! cmdHelp.HasCmdletBinding)
                {
                    cmdHelp.Parameters.RemoveAll(p => string.Compare(p.Name, MAML.Constants.NoCommonParameter, true) == 0);
                }
                cmdHelp.Syntax.ForEach(si => si.HasCmdletBinding = cmdHelp.HasCmdletBinding);

                cmdHelp.Metadata = MetadataUtils.GetCommandHelpBaseMetadata(cmdHelp);
            }
            else
            {
                throw new InvalidOperationException("maml file is invalid");
            }

            return cmdHelp;
        }

        private Collection<Links> ReadRelatedLinks(XmlReader reader)
        {
            Collection<Links> relatedLinks = new();

            if (reader.ReadToFollowing(Constants.MamlCommandRelatedLinksTag))
            {
                if (reader.ReadToDescendant(Constants.MamlNavigationLinkTag))
                {
                    do
                    {
                        var subTree = reader.ReadSubtree();

                        string? linkText = null;
                        string? uri = null;

                        while (subTree.Read())
                        {
                            switch (subTree.Name)
                            {
                                case Constants.MamlLinkTextTag:
                                    linkText = reader.ReadElementContentAsString();
                                    continue;
                                case Constants.MamlUriTag:
                                case Constants.MamlCommandUriTag:
                                    // Support `<command:uri>` for legacy MAML compatibility.
                                    // PowerShell’s built-in MAML reader accepts both `<maml:uri>` and
                                    // `<command:uri>` (matching only the local-name `uri`), so platyPS
                                    // must do the same. This branch can be removed once legacy MAML
                                    // formats are no longer supported.
                                    uri = reader.ReadElementContentAsString();
                                    continue;
                            }
                        }

                        if (linkText != null && uri != null)
                        {
                            relatedLinks.Add(new Links(uri, linkText));
                        }
                    } while (reader.ReadToNextSibling(Constants.MamlNavigationLinkTag));
                }
            }

            return relatedLinks;
        }

        private Collection<Example> ReadExamples(XmlReader reader)
        {
            Collection<Example> examples = new();

            if (reader.ReadToFollowing(Constants.MamlCommandExamplesTag))
            {
                int exampleCounter = 1;

                if (reader.ReadToDescendant(Constants.MamlCommandExampleTag))
                {
                    do
                    {
                        examples.Add(ReadExample(reader.ReadSubtree(), exampleCounter));

                        reader.ReadEndElement();

                        exampleCounter++;
                    } while (reader.ReadToNextSibling(Constants.MamlCommandExampleTag));
                }
            }

            return examples;
        }

        private Example ReadExample(XmlReader reader, int exampleCounter)
        {
            string? title = null;
            string? code = null;

            if (reader.ReadToFollowing(Constants.MamlTitleTag))
            {
                title = reader.ReadElementContentAsString().Trim(' ', '-').Replace($"Example {exampleCounter}: ", string.Empty);
            }

            if (reader.ReadToFollowing(Constants.MamlDevCodeTag))
            {
                code = reader.ReadElementContentAsString();
            }

            StringBuilder remarks = Constants.StringBuilderPool.Get();

            try
            {
                if (reader.ReadToFollowing(Constants.MamlDevRemarksTag))
                {
                    if (reader.ReadToDescendant(Constants.MamlParaTag))
                    {
                        do
                        {
                            var remarkString = reader.ReadElementContentAsString().Trim();
                            if (!string.IsNullOrEmpty(remarkString))
                            {
                                remarks.AppendLine(remarkString);
                                // remarks.AppendLine();
                            }
                        } while (reader.ReadToNextSibling(Constants.MamlParaTag));
                    }

                    if (reader.ReadState != ReadState.EndOfFile)
                    {
                        reader.ReadEndElement();
                    }
                }

                if (title == null || code == null)
                {
                    throw new InvalidDataException("Invalid example data");
                }

                if (!string.IsNullOrEmpty(code))
                {
                    remarks.AppendLine();
                    remarks.AppendLine("```powershell");
                    remarks.AppendLine(code);
                    remarks.AppendLine("```");
                }

                Example exp = new(
                    title,
                    remarks.ToString().Trim()
                    );

                return exp;
            }
            finally
            {
                Constants.StringBuilderPool.Return(remarks);
            }
        }


        private string ReadNotes(XmlReader reader)
        {
            StringBuilder notes = Constants.StringBuilderPool.Get();

            try
            {
                if (reader.ReadToFollowing(Constants.MamlAlertSetTag))
                {
                    if (reader.ReadToDescendant(Constants.MamlAlertTag))
                    {
                        if (reader.ReadToDescendant(Constants.MamlParaTag))
                        {
                            do
                            {
                                notes.AppendLine(reader.ReadElementContentAsString());
                                notes.AppendLine();
                            } while (reader.ReadToNextSibling(Constants.MamlParaTag));
                        }
                    }
                }

                return notes.ToString();
            }
            finally
            {
                Constants.StringBuilderPool.Return(notes);
            }
        }

        /// <summary>
        /// Reads nodes in &lt;command:inputType&gt; or &lt;command:returnValue&gt;
        /// and returns <see cref="InputOutput"/> object if possible.
        /// </summary>
        /// <param name="subTreeReader">Sub tree instance of <see cref="XmlReader"/>.</param>
        private static InputOutput? ReadInputOutput(XmlReader subTreeReader)
        {
            string? typeName = null;
            StringBuilder typeDescription = Constants.StringBuilderPool.Get();

            try
            {
                while (subTreeReader.Read())
                {
                    switch (subTreeReader.Name)
                    {
                        // Supports both `<maml:name>` and `<dev:name>`.
                        // `<dev:name>` is wrong namespace, but used in PlatyPS v1.0.1 
                        case Constants.MamlNameTag:
                        case "dev:name":
                            typeName = subTreeReader.ReadElementContentAsString();
                            continue;
                        case Constants.MamlParaTag:
                            typeDescription.AppendLine(subTreeReader.ReadElementContentAsString().Trim())
                                           .AppendLine();
                            continue;
                    }
                }

                if (typeName is not null)
                {
                    return new InputOutput(typeName, typeDescription.ToString().Trim());
                }

                return null;
            }
            finally
            {
                Constants.StringBuilderPool.Return(typeDescription);
            }
        }

        private List<InputOutput> ReadInput(XmlReader reader)
        {
            List<InputOutput> inputItem = new();

            if (reader.ReadToFollowing(Constants.MamlCommandInputTypesTag))
            {
                if (reader.ReadToDescendant(Constants.MamlCommandInputTypeTag))
                {
                    do
                    {
                        var input = ReadInputOutput(reader.ReadSubtree());
                        if (input is not null)
                        {
                            inputItem.Add(input);
                        }
                    } while (reader.ReadToNextSibling(Constants.MamlCommandInputTypeTag));
                }
            }

            return inputItem;
        }

        private List<InputOutput> ReadOutput(XmlReader reader)
        {
            List<InputOutput> outputItem = new();

            if (reader.ReadToFollowing(Constants.MamlCommandReturnValuesTag))
            {
                if (reader.ReadToDescendant(Constants.MamlCommandReturnValueTag))
                {
                    do
                    {
                        var output = ReadInputOutput(reader.ReadSubtree());
                        if (output is not null)
                        {
                            outputItem.Add(output);
                        }
                    } while (reader.ReadToNextSibling(Constants.MamlCommandReturnValueTag));
                }
            }

            return outputItem;
        }

        private Collection<Parameter> ReadParameters(XmlReader reader, int parameterSetCount)
        {
            Collection<Parameter> parameters = new();

            if (reader.ReadToFollowing(Constants.MamlCommandParametersTag))
            {
                if (reader.ReadToDescendant(Constants.MamlCommandParameterTag))
                {
                    do
                    {
                        parameters.Add(ReadParameter(reader.ReadSubtree(), parameterSetCount));
                    } while (reader.ReadToNextSibling(Constants.MamlCommandParameterTag));
                }
            }

            return parameters;
        }

        private Collection<SyntaxItem> ReadSyntaxItems(XmlReader reader)
        {
            Collection<SyntaxItem> items = new();

            int unnamedParameterSetIndex = 1;

            if (reader.ReadToFollowing(Constants.MamlSyntaxTag))
            {
                if(reader.ReadToDescendant(Constants.MamlSyntaxItemTag))
                {
                    do
                    {
                        var unnamedParameterSetName = string.Format(Constants.UnnamedParameterSetTemplate, unnamedParameterSetIndex);

                        var syn = ReadSyntaxItem(reader.ReadSubtree(), unnamedParameterSetName);

                        if (syn is not null)
                        {
                            items.Add(syn);
                        }

                        // needed to go to next command:syntaxitem
                        reader.MoveToElement();

                        unnamedParameterSetIndex++;

                    } while (reader.ReadToNextSibling(Constants.MamlSyntaxItemTag));
                }
            }

            return items;
        }

        private SyntaxItem? ReadSyntaxItem(XmlReader reader, string unnamedParameterSetName)
        {
            if (reader.ReadToDescendant(Constants.MamlNameTag))
            {
                string commandName = reader.ReadElementContentAsString();

                SyntaxItem syntaxItem = new SyntaxItem(
                    commandName,
                    unnamedParameterSetName,
                    isDefaultParameterSet: false);

                int position = int.MaxValue;
                List<SyntaxParameter> positionalSyntaxParameters = [];
                while (reader.ReadToNextSibling(Constants.MamlCommandParameterTag))
                {
                    var syntaxParameter = ReadSyntaxParameter(reader.ReadSubtree());
                    syntaxItem.SyntaxParameters.Add(syntaxParameter);
                    if (syntaxParameter.IsPositional)
                    {
                        positionalSyntaxParameters.Add(syntaxParameter);
                        // set the position value to the minimum value in each parameter
                        if (int.TryParse(syntaxParameter.Position, NumberStyles.None, CultureInfo.InvariantCulture, out var p))
                        {
                            position = Math.Min(p, position);
                        }
                    }
                }

                // re-numbering positional parameters from the minimum value
                foreach (var p in positionalSyntaxParameters.OrderBy(p => int.Parse(p.Position)))
                {
                    p.Position = (position++).ToString();
                }

                return syntaxItem;
            }

            return null;
        }

        private SyntaxParameter ReadSyntaxParameter(XmlReader reader)
        {
            string name = string.Empty;
            string type = string.Empty;
            string position = Constants.NamedString;
            bool required = false;

            reader.Read();

            if (reader.HasAttributes)
            {
                if (reader.MoveToAttribute("required"))
                {
                    bool.TryParse(reader.Value, out required);
                }

                if (reader.MoveToAttribute("position"))
                {
                    // Value is like '0' or 'named'
                    position = reader.Value;
                }

                reader.MoveToElement();
            }

            if (reader.ReadToDescendant(Constants.MamlNameTag))
            {
                name = reader.ReadElementContentAsString();
            }

            // We read the next element and check the name as it could parameterValue or dev:type
            while (reader.Read())
            {
                if (string.Equals(reader.Name, Constants.MamlCommandParameterValueTag, StringComparison.OrdinalIgnoreCase))
                {
                    type = reader.ReadElementContentAsString();
                }
                else if (string.IsNullOrEmpty(type)
                         && string.Equals(reader.Name, Constants.MamlDevTypeTag, StringComparison.OrdinalIgnoreCase))
                {
                    if (reader.ReadToDescendant(Constants.MamlNameTag))
                    {
                        type = reader.ReadElementContentAsString();
                    }
                }
            }

            if (string.IsNullOrEmpty(type))
            {
                throw new InvalidDataException($"Invalid syntaxItem.parameter data: <command:parameterValue> or <dev:type> is none");
            }

            SyntaxParameter syntaxParameter = new SyntaxParameter(name)
            {
                IsMandatory = required,
                ParameterType = type,
                IsPositional = int.TryParse(position, NumberStyles.None, CultureInfo.InvariantCulture, out _),
                Position = position,
                IsSwitchParameter = type is "SwitchParameter" or "System.Management.Automation.SwitchParameter",
            };

            // need to go the end of command:parameter
            if (reader.ReadState != ReadState.EndOfFile)
            {
                reader.ReadEndElement();
            }

            return syntaxParameter;
        }

        private Parameter ReadParameter(XmlReader reader, int parameterSetCount)
        {
            string name = string.Empty;
            string type = string.Empty;
            string position = Constants.NamedString;
            string? defaultValue = null;
            List<string> acceptedValues = new();
            bool required = false;
            bool variableLength = false;
            bool globbing = false;
            bool pipelineInput = false;
            string? aliases = null;

            reader.Read();

            if (reader.HasAttributes)
            {
                if (reader.MoveToAttribute("required"))
                {
                    bool.TryParse(reader.Value, out required);
                }

                if (reader.MoveToAttribute("variableLength"))
                {
                    bool.TryParse(reader.Value, out variableLength);
                }

                if (reader.MoveToAttribute("globbing"))
                {
                    bool.TryParse(reader.Value, out globbing);
                }

                if (reader.MoveToAttribute("pipelineInput"))
                {
                    // Value is like 'True (ByPropertyName, ByValue)' or 'False'
                    pipelineInput = reader.Value.StartsWith(Constants.TrueString, StringComparison.OrdinalIgnoreCase) ? true : false;
                }

                if (reader.MoveToAttribute("position"))
                {
                    // Value is like '0' or 'named'
                    position = reader.Value;
                }

                if (reader.MoveToAttribute("aliases"))
                {
                    aliases = reader.Value;
                }

                reader.MoveToElement();
            }

            if (reader.ReadToDescendant(Constants.MamlNameTag))
            {
                name = reader.ReadElementContentAsString();
            }

            string description = ReadDescription(reader);

            // We read the next element and check the name as it could parameterValue or parameterGroup or dev:type
            while (reader.Read())
            {
                if (string.Equals(reader.Name, Constants.MamlCommandParameterValueTag, StringComparison.OrdinalIgnoreCase))
                {
                    // needed to move the reader ahead. The element has type name but not always. dev:type is more reliable.
                    _ = reader.ReadElementContentAsString();
                }
                else if (string.Equals(reader.Name, Constants.MamlCommandParameterValueGroupTag, StringComparison.OrdinalIgnoreCase))
                {
                    if (reader.ReadToDescendant(Constants.MamlCommandParameterValueTag))
                    {
                        do
                        {
                            acceptedValues.Add(reader.ReadElementContentAsString());
                        } while (reader.ReadToNextSibling(Constants.MamlCommandParameterValueTag));
                    }
                }
                else if (string.Equals(reader.Name, Constants.MamlDevTypeTag, StringComparison.OrdinalIgnoreCase))
                {
                    if (reader.ReadToDescendant(Constants.MamlNameTag))
                    {
                        type = reader.ReadElementContentAsString();
                    }
                }
                else if (string.Equals(reader.Name, Constants.MamlDevDefaultValueTag, StringComparison.OrdinalIgnoreCase))
                {
                    defaultValue = reader.ReadElementContentAsString();
                }
            }

            // Parameter parameter = new Parameter(name, type, position);
            Parameter parameter = new Parameter(name, type);
            parameter.DefaultValue = defaultValue ?? string.Empty;
            parameter.AddAcceptedValueRange(acceptedValues);
            parameter.Description = description;
            // we will set the required attributed to all parameter sets since MAML doesn't have a way to disambiguate.
            parameter.ParameterSets.ForEach(x => x.IsRequired = required);
            parameter.VariableLength = variableLength;
            parameter.SupportsWildcards = globbing;
            if (aliases is not null && !string.Equals(aliases.Trim(), Constants.NoneString, StringComparison.OrdinalIgnoreCase))
            {
                parameter.Aliases = aliases.Split(Constants.Comma)
                    .Select(alias => alias.Trim())
                    .Where(alias => alias.Length > 0)
                    .ToList();
            }

            // need to go the end of command:parameter
            if (reader.ReadState != ReadState.EndOfFile)
            {
                reader.ReadEndElement();
            }

            return parameter;
        }

        private string? ReadSynopsis(XmlReader reader)
        {
            string? synopsis = null;

            if (reader.ReadToNextSibling(Constants.MamlDescriptionTag))
            {
                if (reader.ReadToDescendant(Constants.MamlParaTag))
                {
                    synopsis = reader.ReadElementContentAsString();
                }
            }

            return synopsis;
        }

        private string ReadDescription(XmlReader reader)
        {
            StringBuilder description = Constants.StringBuilderPool.Get();

            try
            {
                if (reader.ReadToFollowing(Constants.MamlDescriptionTag))
                {
                    if (reader.ReadToDescendant(Constants.MamlParaTag))
                    {
                        do
                        {
                            description.AppendLine(reader.ReadElementContentAsString());
                            description.AppendLine();
                        } while (reader.ReadToNextSibling(Constants.MamlParaTag));
                    }
                }

                reader.ReadEndElement();

                var descText = description.ToString().TrimEnd(Environment.NewLine.ToCharArray());
                return descText;
            }
            finally
            {
                Constants.StringBuilderPool.Return(description);
            }
        }
    }
}
