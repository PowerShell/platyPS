// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

using System.Collections.Generic;
using System.Xml.Serialization;

namespace Microsoft.PowerShell.PlatyPS.MAML
{
    /// <summary>
    ///     Represents a "parameter" element in a Powershell MAML help document.
    /// </summary>
    [XmlRoot("parameter", Namespace = Constants.XmlNamespace.Command)]
    public class Parameter
    {
        /// <summary>
        ///     The parameter name ("maml:name").
        /// </summary>
        [XmlElement("name", Namespace = Constants.XmlNamespace.MAML, Order = 0)]
        public string Name { get; set; } = string.Empty;

        /// <summary>
        ///     The parameter's detailed description (one or more paragraphs; "maml:description/maml:para").
        /// </summary>
        [XmlArray("description", Namespace = Constants.XmlNamespace.MAML, Order = 1)]
        [XmlArrayItem("para", Namespace = Constants.XmlNamespace.MAML)]
        public List<string> Description { get; set; } = new List<string>();

        /// <summary>
        ///     The parameter value group information ("command:parameterValueGroup").
        /// </summary>
        [XmlArray("parameterValueGroup", Namespace = Constants.XmlNamespace.Command, Order = 2)]
        [XmlArrayItem("parameterValue", Namespace = Constants.XmlNamespace.Command)]
        public List<ParameterValue>? ParameterValueGroup { get; set; }

        /// <summary>
        ///     The parameter value information ("command:parameterValue").
        /// </summary>
        [XmlElement("parameterValue", Namespace = Constants.XmlNamespace.Command, Order = 3)]
        public ParameterValue? Value { get; set; }

        [XmlElement("type", Namespace = Constants.XmlNamespace.Dev, Order = 4)]
        public DataType? Type { get; set; }

        /// <summary>
        ///     The documented default value of the parameter.
        /// </summary>
        [XmlElement("defaultValue", Namespace = Constants.XmlNamespace.Dev, Order = 5)]
        public string? DefaultValue { get; set; }

        /// <summary>
        ///     Is the parameter mandatory?
        /// </summary>
        [XmlAttribute("required")]
        public bool IsMandatory { get; set; }

        [XmlAttribute("variableLength")]
        public bool VariableLength { get; set; }

        /// <summary>
        ///     Does the parameter support globbing (wildcards)?
        /// </summary>
        [XmlAttribute("globbing")]
        public bool SupportsGlobbing { get; set; }

        /// <summary>
        ///     Can the parameter accept its value from the pipeline?
        /// </summary>
        /// <remarks>
        ///     Either "true (ByValue)", "true (ByPropertyName)", "true (ByValue, ByPropertyName)", or "false".
        /// </remarks>
        [XmlAttribute("pipelineInput")]
        public string PipelineInputString
        {
            set { throw new System.NotImplementedException(); }
            get
            {
                return SupportsPipelineInput switch
                {
                    PipelineInputType.None => "false",
                    PipelineInputType.ByValue => "true (ByValue)",
                    PipelineInputType.ByPropertyName => "true (ByPropertyName)",
                    PipelineInputType.ByValueAndByPropertyName => "true (ByValue, ByPropertyName)",
                    _ => "false"
                };
            }
        }

        [XmlIgnore]
        public PipelineInputType SupportsPipelineInput { get; set; }

        /// <summary>
        ///     The parameter's position.
        /// </summary>
        /// <remarks>
        ///     Either "named", or the 0-based position of the parameter.
        /// </remarks>
        [XmlAttribute("position")]
        public string Position { get; set; } = "named";

        /// <summary>
        ///     The parameter's aliases.
        /// </summary>
        [XmlAttribute("aliases")]
        public string Aliases { get; set; } = "none";
    }
}
