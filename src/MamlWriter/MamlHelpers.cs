// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

using System;
using System.IO;
using System.Collections.Generic;
using System.Xml.Serialization;
using System.Linq;
using Microsoft.PowerShell.PlatyPS;
using Microsoft.PowerShell.PlatyPS.Model;
using System.Text;

namespace Microsoft.PowerShell.PlatyPS.MAML
{
    /// <summary>
    ///     Represents a "command:syntaxItem" element in a Powershell MAML help document.
    /// </summary>
    public class MamlConversionHelper
    {

        /// <summary>
        /// Write the help items to a file.
        /// </summary>
        public static FileInfo WriteToFile(HelpItems helpItems, string path, Encoding encoding)
        {
            var outputFile = new FileInfo(path);
            using(var fs = new FileStream(outputFile.FullName, outputFile.Exists ? FileMode.Truncate : FileMode.OpenOrCreate, FileAccess.ReadWrite))
            using(var writer = new StreamWriter(fs, encoding))
            {
                helpItems.WriteTo(writer);
            }

            return new FileInfo(outputFile.FullName);
        }

        /// <summary>
        /// Convert a collection of platyPS CommandHelp objects into a MAML HelpItems object which can be serialized to XML.
        /// </summary>
        public static HelpItems ConvertCommandHelpToMamlHelpItems(List<CommandHelp> commandHelp)
        {
            var helpItems = new HelpItems();
            foreach(var command in commandHelp)
            {
                if (command is not null)
                {
                    var onlineHelpUri = command.Metadata?["HelpUri"]?.ToString();

                    var mamlCommand = ConvertCommandHelpToMamlCommand(command);

                    if (onlineHelpUri is not null)
                    {
                        mamlCommand.RelatedLinks.Insert(0, new NavigationLink { LinkText = "Online Version", Uri = onlineHelpUri });
                    }

                    helpItems.Commands.Add(mamlCommand);
                }
            }
            return helpItems;
        }

        /// <summary>
        /// Convert the CommandHelp object into the serializable XML
        /// </summary>
        public static Command ConvertCommandHelpToMamlCommand(CommandHelp commandHelp)
        {
            var command = new Command();
            command.Details = ConvertCommandDetails(commandHelp);

            // We don't break up these lines, but provide a single paragraph
            // to get better formatting.
            if (commandHelp.Description is not null)
            {
                command.Description.Add(commandHelp.Description);
            }

            // Notes are reconstituted as Alerts in AlertSet
            // We don't break up these lines, but provide a single paragraph
            // to get better formatting.
            if (commandHelp.Notes is not null)
            {
                AlertItem alert = new();
                alert.Remark.Add(commandHelp.Notes);
                command.AlertSet.Add(alert);
            }

            if (commandHelp.Syntax is not null)
            {
                foreach (var syntax in commandHelp.Syntax)
                {
                    command.Syntax.Add(ConvertSyntax(syntax, commandHelp.Parameters));
                }
            }

            if (commandHelp.Examples is not null)
            {
                int exampleNumber = 0;
                foreach (var example in commandHelp.Examples)
                {
                    exampleNumber++;
                    command.Examples.Add(ConvertExample(example, exampleNumber));
                }
            }

            if (commandHelp.Parameters is not null)
            {
                foreach (var parameter in commandHelp.Parameters)
                {
                    command.Parameters.Add(ConvertParameter(parameter));
                }
            }

            if (commandHelp.Inputs is not null && commandHelp.Inputs.Count > 0)
            {
                command.InputTypes.AddRange(ConvertInputOutput(commandHelp.Inputs));
            }

            if (commandHelp.Outputs is not null && commandHelp.Outputs.Count > 0)
            {
                command.ReturnValues.AddRange(ConvertInputOutput(commandHelp.Outputs));
            }

            if (commandHelp.RelatedLinks is not null)
            {
                foreach (var link in commandHelp.RelatedLinks)
                {
                    command.RelatedLinks.Add(ConvertLink(link));
                }
            }

            return command;
        }

        private static IEnumerable<CommandValue> ConvertInputOutput(List<Model.InputOutput> inputOutput)
        {
            foreach(var io in inputOutput)
            {
                var newInputOutput = new CommandValue();
                var dataType = new DataType();
                dataType.Name = io.Typename;
                newInputOutput.DataType = dataType;
                newInputOutput.Description.Add(io.Description);
                yield return newInputOutput;
            }
        }

        private static SyntaxItem ConvertSyntax(Model.SyntaxItem syntax, List<Model.Parameter> parameters)
        {
            var newSyntax = new SyntaxItem();
            var firstSpace = syntax.CommandName.IndexOf(' ');
            if (firstSpace == -1)
            {
                newSyntax.CommandName = syntax.CommandName;
            }
            else
            {
                newSyntax.CommandName = syntax.CommandName.Substring(0, firstSpace);
            }
            syntax.SortParameters();
            newSyntax.Parameters.AddRange(syntax.SyntaxParameters.Select(sp => ConvertSyntaxParameter(sp, parameters)));

            return newSyntax;
        }

        private static PipelineInputType GetPipelineInputType(Model.Parameter parameter)
        {
            var pipelineInput = PipelineInputType.None;

            bool byValue = parameter.ParameterSets.Any(ps => ps.ValueFromPipeline);
            bool byPropertyName = parameter.ParameterSets.Any(ps => ps.ValueFromPipelineByPropertyName);

            if (byValue && byPropertyName)
            {
                pipelineInput = PipelineInputType.ByValue | PipelineInputType.ByPropertyName;
            }
            else if (byValue)
            {
                pipelineInput = PipelineInputType.ByValue;
            }
            else if (byPropertyName)
            {
                pipelineInput = PipelineInputType.ByPropertyName;
            }

            return pipelineInput;
        }

        private static ParameterValue? GetParameterValue(Model.Parameter parameter)
        {
            // dont render <command:parameterValue> element when the parameter type is SwitchParameter
            if (parameter.Type is "SwitchParameter" or "System.Management.Automation.SwitchParameter")
            {
                return null;
            }

            var parameterValue = new ParameterValue();
            if (parameter is not null)
            {
                parameterValue.DataType = parameter.Type;
                parameterValue.IsVariableLength = parameter.VariableLength;
                // Should be `true`. This indicates not the parameter is mandatory or not, but the parameter **value** is mandatory or not.
                // The parameter which parameter value is not required is SwitchParameter, but SwitchParameter does not ouput this element itself.
                parameterValue.IsMandatory = true;
            }
            return parameterValue;
        }

        private static Parameter ConvertParameter(Model.Parameter parameter)
        {
            var newParameter = new MAML.Parameter();
            newParameter.Name = parameter.Name;
            newParameter.IsMandatory = parameter.ParameterSets.Any(x => x.IsRequired);
            newParameter.SupportsGlobbing = parameter.SupportsWildcards;
            var pSet = parameter.ParameterSets.FirstOrDefault();
            newParameter.Position = pSet is null ? Model.Constants.NamedString : pSet.Position;
            newParameter.Value = GetParameterValue(parameter);
            newParameter.Type = new DataType() { Name = parameter.Type };
            newParameter.SupportsPipelineInput = GetPipelineInputType(parameter);
            newParameter.DefaultValue = string.IsNullOrEmpty(parameter.DefaultValue) ? null : parameter.DefaultValue;

            if (parameter.Description is not null)
            {
                foreach(string s in parameter.Description.Split(new string[] { "\n\n" }, StringSplitOptions.None))
                {
                    newParameter.Description.Add(s.Trim());
                }
            }

            if (parameter.Aliases.Count > 0)
            {
                newParameter.Aliases = string.Join(", ", parameter.Aliases);
            }

            if (parameter.AcceptedValues.Count > 0)
            {
                var acceptedValues = parameter.AcceptedValues.Select(val => new ParameterValue() { DataType = val });
                newParameter.ParameterValueGroup = acceptedValues.ToList();
            }

            return newParameter;
        }

        private static Parameter ConvertSyntaxParameter(Model.SyntaxParameter syntaxParam, List<Model.Parameter> parameters)
        {
            var newParameter = new MAML.Parameter()
            {
                Name = syntaxParam.ParameterName,
                IsMandatory = syntaxParam.IsMandatory,
                Position = syntaxParam.Position,
            };
            if (syntaxParam.IsSwitchParameter)
            {
                newParameter.Type = new DataType()
                {
                    Name = "System.Management.Automation.SwitchParameter"
                };
            }
            else
            {
                newParameter.Value = new MAML.ParameterValue()
                {
                    DataType = syntaxParam.ParameterType,
                    IsMandatory = true
                };

                var parameter = parameters.FirstOrDefault(p => string.Equals(p.Name, syntaxParam.ParameterName, StringComparison.Ordinal));
                if (parameter is not null)
                {
                    newParameter.Type = new DataType()
                    {
                        Name = parameter.Type
                    };
                    if (parameter.Aliases.Count > 0)
                    {
                        newParameter.Aliases = string.Join(", ", parameter.Aliases);
                    }
                    if (parameter.AcceptedValues.Count > 0)
                    {
                        var acceptedValues = parameter.AcceptedValues.Select(val => new ParameterValue() { DataType = val });
                        newParameter.ParameterValueGroup = acceptedValues.ToList();
                    }
                }
            }
            return newParameter;
        }

        private static CommandExample ConvertExample(Example example, int exampleNumber)
        {
            var tempDescription = new List<string>();
            var newExample = new CommandExample();
            newExample.Title = string.Format($"--------- {example.Title} ---------");
            foreach(string s in example.Remarks.Split(new string[] { "\n\n" }, StringSplitOptions.None))
            {
                tempDescription.Add(s.Trim());
            }

            for (int i = 0; i < tempDescription.Count; i++)
            {
                newExample.Description.Add(tempDescription[i]);

                // Add an empty line after each item except the last
                if (i < tempDescription.Count - 1)
                {
                    newExample.Description.Add("__REMOVE_ME_LINE_BREAK__"); // Non-breaking space for empty line
                }
            }

            return newExample;
        }

        private static NavigationLink ConvertLink(Links link)
        {
            var newLink = new NavigationLink();
            newLink.LinkText = link.LinkText;
            newLink.Uri = link.Uri;
            return newLink;
        }

        private static CommandDetails ConvertCommandDetails(CommandHelp commandHelp)
        {
            var details = new CommandDetails();
            details.Name = commandHelp.Title;
            string[] verbNoun = commandHelp.Title.Split('-');

            if (verbNoun.Length == 2)
            {
                details.Verb = verbNoun[0];
                details.Noun = verbNoun[1];
            }
            else
            {
                details.Verb = commandHelp.Title;
                details.Noun = string.Empty;
            }

            details.Synopsis.Add(commandHelp.Synopsis);
            return details;
        }

    }
}
