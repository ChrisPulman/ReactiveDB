// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.State;

namespace ReactiveDB.UI.Data.Web;

/// <summary>Address of an S3 bucket and the folder in it.</summary>
/// <param name="Bucket">Address without a query, to which the keys of files are added.</param>
/// <param name="Prefix">Folder with a slash at its end, or an empty string for the whole bucket.</param>
internal sealed record BucketAddress(Uri Bucket, string Prefix)
{
    /// <summary>Start of the addresses that S3 tools use.</summary>
    private const string ToolPrefix = "s3://";

    /// <summary>End of the server names of Amazon.</summary>
    private const string Amazon = ".amazonaws.com";

    /// <summary>Name of the service in server names of Amazon.</summary>
    private const string Service = "s3";

    /// <summary>Largest prefix in UTF-8 bytes.</summary>
    private const int LongestPrefix = 1024;

    /// <summary>Gets a short name for the files: the last folder, or the bucket.</summary>
    internal string Name
    {
        get
        {
            var folder = Last(Prefix);
            var name = folder.Length == 0 ? Uri.UnescapeDataString(Last(Bucket.AbsolutePath)) : folder;
            return LocalNames.Safe(name.Length == 0 ? Bucket.Host.Split('.')[0] : name);
        }
    }

    /// <summary>Checks the address and folder that the user typed.</summary>
    /// <param name="address">Address of the bucket.</param>
    /// <returns>What is wrong, or null.</returns>
    internal static string? Problem(string address)
    {
        if (address.StartsWith(ToolPrefix, StringComparison.OrdinalIgnoreCase))
        {
            return address.Length > ToolPrefix.Length && address[ToolPrefix.Length] is not '/' ? null : "Write the name of the bucket after s3://.";
        }

        return WebAddress.Problem(address) ?? (WebAddress.HasQuery(WebAddress.Parse(address))
            ? "This address has a signature or other additions after the question mark, so it belongs to a single file. Use \"Open from the web\" for it."
            : null);
    }

    /// <summary>Reads the address and folder that the user typed. A folder can also be part of the address.</summary>
    /// <param name="address">Address of the bucket.</param>
    /// <param name="folder">Folder or start of the names.</param>
    /// <returns>The place.</returns>
    /// <exception cref="InputException">The address cannot be used.</exception>
    internal static BucketAddress Parse(string address, string folder)
    {
        if (Problem(address) is { } problem)
        {
            throw new InputException(problem);
        }

        var (bucket, start) = address.StartsWith(ToolPrefix, StringComparison.OrdinalIgnoreCase) ? FromTool(address[ToolPrefix.Length..]) : Split(WebAddress.Parse(address));
        var prefix = Complete(start) + Complete(folder.TrimStart('/'));
        return System.Text.Encoding.UTF8.GetByteCount(prefix) > LongestPrefix ? throw new InputException("The folder is too long. S3 storage allows 1,024 bytes.") : new(bucket, prefix);
    }

    /// <summary>Writes the address of a bucket of Amazon for another region.</summary>
    /// <param name="bucket">Address of the bucket.</param>
    /// <param name="region">Region that the server named.</param>
    /// <returns>The address, or null for other servers.</returns>
    internal static Uri? InRegion(Uri bucket, string region)
    {
        var labels = bucket.Host.Split('.');
        var service = ServicePart(labels);
        return service < 0 || Uri.CheckHostName(region) is not UriHostNameType.Dns
            ? null
            : new Uri($"https://{string.Concat(Array.ConvertAll(labels[..service], static label => $"{label}."))}{Service}.{region}{Amazon}{bucket.AbsolutePath}");
    }

    /// <summary>Reads an address of S3 tools, which does not name a server.</summary>
    /// <param name="text">Bucket and folder.</param>
    /// <returns>Address of the bucket at Amazon, and the folder.</returns>
    /// <exception cref="InputException">The bucket name is not valid.</exception>
    private static (Uri Bucket, string Start) FromTool(string text)
    {
        var end = text.IndexOf('/');
        var name = end < 0 ? text : text[..end];
        if (Uri.CheckHostName(name) is not UriHostNameType.Dns)
        {
            throw new InputException("Bucket names have only letters, digits, periods and hyphens.");
        }

        // A certificate of Amazon covers only one part before the service, so names with periods follow the server.
        var address = name.Contains('.') ? $"https://{Service}{Amazon}/{name}" : $"https://{name}.{Service}{Amazon}/";
        return (new(address), end < 0 ? string.Empty : text[(end + 1)..]);
    }

    /// <summary>Separates the folder from an address of Amazon. Other servers can have the bucket at any place of the path.</summary>
    /// <param name="address">Address.</param>
    /// <returns>Address of the bucket, and the folder.</returns>
    private static (Uri Bucket, string Start) Split(Uri address)
    {
        var service = ServicePart(address.Host.Split('.'));
        var path = address.AbsolutePath.TrimStart('/');
        var end = path.IndexOf('/');
        return service switch
        {
            < 0 => (address, string.Empty),
            > 0 => (new(address.GetLeftPart(UriPartial.Authority)), Uri.UnescapeDataString(path)),
            _ when end < 0 => (address, string.Empty),
            _ => (new($"{address.GetLeftPart(UriPartial.Authority)}/{path[..end]}"), Uri.UnescapeDataString(path[(end + 1)..])),
        };
    }

    /// <summary>Adds the slash at the end of a folder, so that folders with a longer name are left out.</summary>
    /// <param name="folder">Folder.</param>
    /// <returns>The folder, or an empty string.</returns>
    private static string Complete(string folder) => folder.Length == 0 || folder.EndsWith('/') ? folder : $"{folder}/";

    /// <summary>Finds the service in the name of a server of Amazon. The parts before it are the bucket.</summary>
    /// <param name="labels">Parts of the name.</param>
    /// <returns>Position of the service, with or without an old region behind a hyphen, or a negative number for other servers.</returns>
    private static int ServicePart(string[] labels) => string.Join('.', labels).EndsWith(Amazon, StringComparison.OrdinalIgnoreCase)
        ? Array.FindLastIndex(labels, static label => label.Equals(Service, StringComparison.OrdinalIgnoreCase) || label.StartsWith($"{Service}-", StringComparison.OrdinalIgnoreCase))
        : -1;

    /// <summary>Gets the last folder of a path.</summary>
    /// <param name="path">Path.</param>
    /// <returns>The folder, or an empty string.</returns>
    private static string Last(string path)
    {
        var trimmed = path.TrimEnd('/');
        return trimmed[(trimmed.LastIndexOf('/') + 1)..];
    }
}
