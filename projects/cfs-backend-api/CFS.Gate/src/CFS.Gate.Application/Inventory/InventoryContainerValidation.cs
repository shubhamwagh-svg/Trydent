using System.Text.RegularExpressions;
using CFS.Gate.Application.Common.Exceptions;
using CFS.Gate.Application.Inventory.Models;

namespace CFS.Gate.Application.Inventory;

public static partial class InventoryContainerValidation
{
    public const int MaxBulkItems = 500;

    [GeneratedRegex("^[A-Z]{4}\\d{7}$", RegexOptions.CultureInvariant)]
    private static partial Regex ContainerNoRegex();

    [GeneratedRegex("^[A-Z0-9]{4}$", RegexOptions.CultureInvariant)]
    private static partial Regex IsoCodeRegex();

    private static readonly Dictionary<string, string> AllowedSizeTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        ["20' GP"] = "20' GP",
        ["20'GP"] = "20' GP",
        ["20 GP"] = "20' GP",
        ["20GP"] = "20' GP",
        ["20' DRY"] = "20' GP",
        ["20 DRY"] = "20' GP",
        ["20FT"] = "20' GP",
        ["20 FT"] = "20' GP",
        ["20'"] = "20' GP",
        ["20"] = "20' GP",
        ["40' GP"] = "40' GP",
        ["40'GP"] = "40' GP",
        ["40 GP"] = "40' GP",
        ["40GP"] = "40' GP",
        ["40' DRY"] = "40' GP",
        ["40 DRY"] = "40' GP",
        ["40FT"] = "40' GP",
        ["40 FT"] = "40' GP",
        ["40'"] = "40' GP",
        ["40"] = "40' GP",
        ["40' HC"] = "40' HC",
        ["40'HC"] = "40' HC",
        ["40 HC"] = "40' HC",
        ["40HC"] = "40' HC",
        ["40' HQ"] = "40' HC",
        ["45' HC"] = "45' HC",
        ["45'HC"] = "45' HC",
        ["45 HC"] = "45' HC",
        ["45HC"] = "45' HC",
        ["45FT"] = "45' HC",
        ["45 FT"] = "45' HC",
        ["45'"] = "45' HC",
        ["45"] = "45' HC",
        ["20' OT"] = "20' OT",
        ["20'OT"] = "20' OT",
        ["20 OT"] = "20' OT",
        ["20OT"] = "20' OT",
        ["40' REEFER"] = "40' Reefer",
        ["40'REEFER"] = "40' Reefer",
        ["40 REEFER"] = "40' Reefer",
        ["40REEFER"] = "40' Reefer",
        ["40' RF"] = "40' Reefer",
        ["40'RF"] = "40' Reefer",
        ["40 RF"] = "40' Reefer",
        ["40RF"] = "40' Reefer"
    };

    private static readonly Dictionary<string, string> AllowedYardStatuses = new(StringComparer.OrdinalIgnoreCase)
    {
        ["IN YARD"] = "In Yard",
        ["IN_YARD"] = "In Yard",
        ["INYARD"] = "In Yard",
        ["HOLD"] = "Hold",
        ["ON HOLD"] = "Hold",
        ["ON_HOLD"] = "Hold",
        ["READY OUT"] = "Ready Out",
        ["READY_OUT"] = "Ready Out",
        ["READYOUT"] = "Ready Out",
        ["OVERSTAY"] = "Overstay"
    };

    private static readonly HashSet<string> AllowedTiers = new(StringComparer.OrdinalIgnoreCase)
    {
        "G", "1", "2", "3"
    };

    public sealed record ValidatedAddFields(
        string ContainerNo,
        string? IsoCode,
        string SizeType,
        string Line,
        string FullEmpty,
        string YardStatus,
        YardSlotDto? YardSlot,
        string? CustomerName,
        string? BookingNo,
        string? SealNo,
        int? GrossWeightKg,
        bool IsHazardous);

    public sealed record ValidatedEditFields(
        string ContainerNo,
        string? IsoCode,
        string SizeType,
        string Line,
        string FullEmpty,
        string? CustomerName,
        string? BookingNo,
        string? SealNo,
        int? GrossWeightKg,
        bool IsHazardous,
        bool IsRename,
        string? Reason);

    public static string NormalizeContainerNo(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return string.Empty;

        return new string(value.Where(char.IsLetterOrDigit).Select(char.ToUpperInvariant).ToArray());
    }

    public static ValidatedAddFields ValidateAdd(AddContainerRequestDto request)
    {
        var errors = new Dictionary<string, List<string>>(StringComparer.Ordinal);

        var (containerNo, isoCode, sizeType, line, fullEmpty, customerName, bookingNo, sealNo, grossWeightKg, isHazardous) =
            ValidateCommonFields(
                request.ContainerNo,
                request.IsoCode,
                request.SizeType,
                request.Line,
                request.FullEmpty,
                request.CustomerName,
                request.BookingNo,
                request.SealNo,
                request.GrossWeightKg,
                request.IsHazardous,
                errors);

        var yardStatus = ValidateYardStatus(request.YardStatus, errors);
        var yardSlot = ValidateYardSlot(request.YardSlot, errors);

        ThrowIfAnyErrors(errors);

        return new ValidatedAddFields(
            containerNo,
            isoCode,
            sizeType,
            line,
            fullEmpty,
            yardStatus,
            yardSlot,
            customerName,
            bookingNo,
            sealNo,
            grossWeightKg,
            isHazardous);
    }

    public static ValidatedEditFields ValidateEdit(string currentContainerNo, EditContainerRequestDto request)
    {
        var errors = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        var cleanCurrentNo = NormalizeContainerNo(currentContainerNo);

        var (containerNo, isoCode, sizeType, line, fullEmpty, customerName, bookingNo, sealNo, grossWeightKg, isHazardous) =
            ValidateCommonFields(
                request.ContainerNo,
                request.IsoCode,
                request.SizeType,
                request.Line,
                request.FullEmpty,
                request.CustomerName,
                request.BookingNo,
                request.SealNo,
                request.GrossWeightKg,
                request.IsHazardous,
                errors);

        var isRename = !string.Equals(cleanCurrentNo, containerNo, StringComparison.OrdinalIgnoreCase);
        string? cleanReason = string.IsNullOrWhiteSpace(request.Reason) ? null : request.Reason.Trim();

        if (isRename)
        {
            if (!string.IsNullOrWhiteSpace(request.PreviousContainerNo))
            {
                var cleanPrev = NormalizeContainerNo(request.PreviousContainerNo);
                if (!string.Equals(cleanPrev, cleanCurrentNo, StringComparison.OrdinalIgnoreCase))
                {
                    AddError(errors, "previousContainerNo", $"previousContainerNo '{cleanPrev}' does not match route container '{cleanCurrentNo}'.");
                }
            }

            if (string.IsNullOrWhiteSpace(cleanReason))
            {
                AddError(errors, "reason", "Give a reason for changing the container number");
            }
            else if (cleanReason.Length < 3 || cleanReason.Length > 200)
            {
                AddError(errors, "reason", "Reason for changing the container number must be between 3 and 200 characters.");
            }
        }
        else if (cleanReason is not null && cleanReason.Length > 200)
        {
            AddError(errors, "reason", "Reason must be 200 characters or fewer.");
        }

        ThrowIfAnyErrors(errors);

        return new ValidatedEditFields(
            containerNo,
            isoCode,
            sizeType,
            line,
            fullEmpty,
            customerName,
            bookingNo,
            sealNo,
            grossWeightKg,
            isHazardous,
            isRename,
            cleanReason);
    }

    private static (
        string ContainerNo,
        string? IsoCode,
        string SizeType,
        string Line,
        string FullEmpty,
        string? CustomerName,
        string? BookingNo,
        string? SealNo,
        int? GrossWeightKg,
        bool IsHazardous)
        ValidateCommonFields(
            string? rawContainerNo,
            string? rawIsoCode,
            string? rawSizeType,
            string? rawLine,
            string? rawFullEmpty,
            string? rawCustomerName,
            string? rawBookingNo,
            string? rawSealNo,
            int? grossWeightKg,
            bool? isHazardous,
            Dictionary<string, List<string>> errors)
    {
        var containerNo = NormalizeContainerNo(rawContainerNo);
        if (string.IsNullOrEmpty(containerNo) || !ContainerNoRegex().IsMatch(containerNo))
        {
            AddError(errors, "containerNo", "Container No must be 4 letters + 7 digits");
        }

        string? isoCode = null;
        if (!string.IsNullOrWhiteSpace(rawIsoCode))
        {
            var cleanedIso = new string(rawIsoCode.Where(char.IsLetterOrDigit).Select(char.ToUpperInvariant).ToArray());
            if (!IsoCodeRegex().IsMatch(cleanedIso))
            {
                AddError(errors, "isoCode", "ISO code must be 4 alphanumeric characters (e.g. 22G1, 45G1).");
            }
            else
            {
                isoCode = cleanedIso;
            }
        }

        var trimmedSizeType = string.Join(
            ' ',
            (rawSizeType ?? string.Empty)
                .Replace('\u2019', '\'')
                .Replace('\u2018', '\'')
                .Replace('\u2032', '\'')
                .Replace('`', '\'')
                .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

        string canonicalSizeType;
        if (string.IsNullOrEmpty(trimmedSizeType))
        {
            canonicalSizeType = string.Empty;
            AddError(errors, "sizeType", "Size/Type is required.");
        }
        else if (!AllowedSizeTypes.TryGetValue(trimmedSizeType, out canonicalSizeType!))
        {
            canonicalSizeType = trimmedSizeType;
            AddError(errors, "sizeType", "Size/Type must be one of: 20' GP, 40' GP, 40' HC, 45' HC, 20' OT, 40' Reefer.");
        }

        var line = (rawLine ?? string.Empty).Trim().ToUpperInvariant();
        if (string.IsNullOrEmpty(line))
        {
            AddError(errors, "line", "Shipping line is required.");
        }
        else if (line.Length > 50)
        {
            AddError(errors, "line", "Shipping line must be 50 characters or fewer.");
        }

        var fullEmptyRaw = (rawFullEmpty ?? string.Empty).Trim();
        string fullEmpty;
        if (string.Equals(fullEmptyRaw, "Full", StringComparison.OrdinalIgnoreCase))
        {
            fullEmpty = "Full";
        }
        else if (string.Equals(fullEmptyRaw, "Empty", StringComparison.OrdinalIgnoreCase))
        {
            fullEmpty = "Empty";
        }
        else
        {
            fullEmpty = fullEmptyRaw;
            AddError(errors, "fullEmpty", "Full/Empty must be Full or Empty.");
        }

        var customerName = string.IsNullOrWhiteSpace(rawCustomerName) ? null : rawCustomerName.Trim();
        if (customerName is not null && customerName.Length > 150)
        {
            AddError(errors, "customerName", "Customer name must be 150 characters or fewer.");
        }

        var bookingNo = string.IsNullOrWhiteSpace(rawBookingNo) ? null : rawBookingNo.Trim();
        if (bookingNo is not null && bookingNo.Length > 50)
        {
            AddError(errors, "bookingNo", "Booking No must be 50 characters or fewer.");
        }

        var sealNo = string.IsNullOrWhiteSpace(rawSealNo) ? null : rawSealNo.Trim();
        if (sealNo is not null && sealNo.Length > 50)
        {
            AddError(errors, "sealNo", "Seal No must be 50 characters or fewer.");
        }

        if (grossWeightKg.HasValue && grossWeightKg.Value <= 0)
        {
            AddError(errors, "grossWeightKg", "Gross weight must be greater than 0.");
        }

        return (containerNo, isoCode, canonicalSizeType, line, fullEmpty, customerName, bookingNo, sealNo, grossWeightKg, isHazardous == true);
    }

    private static string ValidateYardStatus(string? rawYardStatus, Dictionary<string, List<string>> errors)
    {
        if (string.IsNullOrWhiteSpace(rawYardStatus))
        {
            return "In Yard";
        }

        if (AllowedYardStatuses.TryGetValue(rawYardStatus.Trim(), out var canonical))
        {
            return canonical;
        }

        AddError(errors, "yardStatus", "Yard status must be In Yard, Hold, Ready Out, or Overstay.");
        return rawYardStatus.Trim();
    }

    private static YardSlotDto? ValidateYardSlot(YardSlotDto? slot, Dictionary<string, List<string>> errors)
    {
        if (slot is null)
            return null;

        var block = string.IsNullOrWhiteSpace(slot.Block) ? null : slot.Block.Trim().ToUpperInvariant();
        var row = string.IsNullOrWhiteSpace(slot.Row) ? null : slot.Row.Trim().ToUpperInvariant();
        var bay = string.IsNullOrWhiteSpace(slot.Bay) ? null : slot.Bay.Trim().ToUpperInvariant();
        var tier = string.IsNullOrWhiteSpace(slot.Tier) ? null : slot.Tier.Trim().ToUpperInvariant();

        if (block is null && row is null && bay is null && tier is null)
            return null;

        if (block is null || row is null || bay is null || tier is null)
        {
            AddError(errors, "yardSlot", "Yard slot requires block, row, bay, and tier (G, 1, 2, or 3).");
            return null;
        }

        if (block.Length > 10 || row.Length > 10 || bay.Length > 10)
        {
            AddError(errors, "yardSlot", "Yard slot block, row, and bay must be 10 characters or fewer.");
        }

        if (!AllowedTiers.Contains(tier))
        {
            AddError(errors, "yardSlot.tier", "Yard slot tier must be G, 1, 2, or 3.");
        }

        return new YardSlotDto(block, row, bay, tier);
    }

    private static void AddError(Dictionary<string, List<string>> errors, string field, string message)
    {
        if (!errors.TryGetValue(field, out var list))
        {
            list = [];
            errors[field] = list;
        }
        list.Add(message);
    }

    private static void ThrowIfAnyErrors(Dictionary<string, List<string>> errors)
    {
        if (errors.Count == 0)
            return;

        var map = errors.ToDictionary(kvp => kvp.Key, kvp => kvp.Value.ToArray(), StringComparer.Ordinal);
        var firstMessage = errors.Values.SelectMany(v => v).FirstOrDefault() ?? "Validation failed.";
        throw InventoryApiException.Validation(firstMessage, map);
    }

    public static readonly IReadOnlyDictionary<string, string> AllowedHoldTypes =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["Customs Hold"] = "Customs Hold",
            ["Damage Hold"] = "Damage Hold",
            ["Finance Hold"] = "Finance Hold",
            ["Operational Hold"] = "Operational Hold",
            ["Inspection Hold"] = "Inspection Hold"
        };

    public sealed record ValidatedHoldCreateFields(
        string ContainerNo,
        string? Ref,
        string Type,
        string Reason,
        string? Material,
        string? Notes,
        string? Remarks);

    public static ValidatedHoldCreateFields ValidateHoldCreate(string containerNo, CreateHoldRequestDto request)
    {
        var errors = new Dictionary<string, List<string>>(StringComparer.Ordinal);

        var rawNo = containerNo ?? string.Empty;
        if (string.IsNullOrWhiteSpace(rawNo)
            || rawNo.Any(char.IsWhiteSpace)
            || !ContainerNoRegex().IsMatch(rawNo))
        {
            AddError(errors, "containerNo", "Container No must be 4 uppercase letters followed by 7 digits (no spaces).");
        }

        string canonicalType = request.Type?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(canonicalType) || !AllowedHoldTypes.TryGetValue(canonicalType, out var mappedType))
        {
            AddError(errors, "type", "Hold type must be Customs Hold, Damage Hold, Finance Hold, Operational Hold, or Inspection Hold.");
        }
        else
        {
            canonicalType = mappedType;
        }

        var reason = request.Reason?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(reason))
        {
            AddError(errors, "reason", "Reason is required.");
        }
        else if (reason.Length > 200)
        {
            AddError(errors, "reason", "Reason must be 200 characters or fewer.");
        }

        var material = string.IsNullOrWhiteSpace(request.Material) ? null : request.Material.Trim();
        if (material is not null && material.Length > 200)
        {
            AddError(errors, "material", "Material must be 200 characters or fewer.");
        }

        var notes = !string.IsNullOrWhiteSpace(request.Notes)
            ? request.Notes.Trim()
            : (string.IsNullOrWhiteSpace(request.Remarks) ? null : request.Remarks.Trim());
        if (notes is not null && notes.Length > 1000)
        {
            AddError(errors, "notes", "Notes must be 1000 characters or fewer.");
        }

        var remarks = string.IsNullOrWhiteSpace(request.Remarks) ? notes : request.Remarks.Trim();
        if (remarks is not null && remarks.Length > 1000)
        {
            AddError(errors, "remarks", "Remarks must be 1000 characters or fewer.");
        }

        var holdRef = string.IsNullOrWhiteSpace(request.Ref) ? null : request.Ref.Trim();
        if (holdRef is not null && holdRef.Length > 50)
        {
            AddError(errors, "ref", "Hold ref must be 50 characters or fewer.");
        }

        ThrowIfAnyErrors(errors);

        return new ValidatedHoldCreateFields(
            ContainerNo: rawNo,
            Ref: holdRef,
            Type: canonicalType,
            Reason: reason,
            Material: material,
            Notes: notes,
            Remarks: remarks);
    }

    public static string? ValidateHoldReleaseNote(string? note, string? remarks)
    {
        var releaseNote = !string.IsNullOrWhiteSpace(note)
            ? note.Trim()
            : (string.IsNullOrWhiteSpace(remarks) ? null : remarks.Trim());

        if (releaseNote is not null && releaseNote.Length > 1000)
        {
            throw InventoryApiException.Validation(
                "Release note must be 1000 characters or fewer.",
                new Dictionary<string, string[]> { ["releaseNote"] = ["Release note must be 1000 characters or fewer."] });
        }

        return releaseNote;
    }
}
