// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

using System;
using System.Linq;
using Markdig.Extensions.AutoLinks;

namespace Microsoft.PowerShell.PlatyPS.Model
{
    /// <summary>
    /// Class to represent the properties of a link in PowerShell help.
    /// </summary>
    public class Links : IEquatable<Links>
    {
        public string Uri { get; set;}
        public string LinkText { get; set;}

        public Links(string uri, string linkText)
        {
            Uri = uri;
            LinkText = linkText;
        }

        /// <summary>
        /// Create a new Links object from an existing one.
        /// </summary>
        /// <param name="link">The link to copy.</param>
        public Links (Links link)
        {
            Uri = link.Uri;
            LinkText = link.LinkText;
        }

        internal string ToRelatedLinksString(string fmt)
        {
            if (string.IsNullOrWhiteSpace(Uri))
            {
                return $"- {LinkText}";
            }

            return string.Format(fmt, string.IsNullOrWhiteSpace(LinkText) ? Uri : LinkText, Uri);
        }

        public bool Equals(Links other)
        {
            if (other is null)
            {
                return false;
            }

            return (string.Compare(Uri, other.Uri, StringComparison.CurrentCulture) == 0 && string.Compare(LinkText, other.LinkText, StringComparison.CurrentCulture) == 0);
        }

        public override bool Equals(object other)
        {
            if (other is null)
            {
                return false;
            }

            if (other is Links link2)
            {
                return Equals(link2);
            }

            return false;
        }

        public override int GetHashCode()
        {
            return (Uri, LinkText).GetHashCode();
        }

        public static bool operator == (Links link1, Links link2)
        {
            if (link1 is not null && link2 is not null)
            {
                return link1.Equals(link2);
            }

            return false;
        }

        public static bool operator != (Links link1, Links link2)
        {
            if (link1 is not null && link2 is not null)
            {
                return ! link1.Equals(link2);
            }

            return false;
        }
    }
}
