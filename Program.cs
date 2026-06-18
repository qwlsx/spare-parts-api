using System;
using System.IO;
using System.Linq;
using System.Globalization;
using System.Text.RegularExpressions;
using System.Collections.Generic;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Hosting;
using Microsoft.AspNetCore.Http;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddOpenApi();

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.UseHttpsRedirection();

// My global in-memory storage for the parsed auto spare parts dataset
List<SparePart> partsList = new List<SparePart>();

// Define the path to the source dataset file
string filePath = "LE.txt";

if (File.Exists(filePath))
{
    Console.WriteLine("Starting to load data file into memory...");
    
    // Using StreamReader to efficiently parse the 600MB+ file line-by-line to prevent high memory spikes
    using (StreamReader reader = new StreamReader(filePath))
    {
        string? line; // Marked as nullable to fix CS8600 warning
        while ((line = reader.ReadLine()) != null)
        {
            if (string.IsNullOrWhiteSpace(line)) continue;

            // The data columns in LE.txt are separated by a Tab character '\t'
            string[] columns = line.Split('\t');

            // According to the LE.txt structure, the real price is at the end of the line
            if (columns.Length >= 3)
            {
                // Clean enclosing quotes from the fields to fix parsing issues and prevent bad JSON formatting
                string cleanSerialNumber = columns[0].Replace("\"", "").Trim();
                string cleanName = columns[1].Replace("\"", "").Trim();
                
                // Extract the real price string from the correct column index (index 10 is the final retail price)
                string rawPrice = "";
                if (columns.Length >= 11)
                {
                    rawPrice = columns[10].Replace("\"", "");
                }
                else
                {
                    rawPrice = columns[columns.Length - 1].Replace("\"", "");
                }

                // Keep only numbers, dots, and commas to prevent any parsing crashes
                string priceString = Regex.Replace(rawPrice, @"[^0-9.,]", "").Replace(',', '.').Trim();

                // Safely parsing the sanitized price string using InvariantCulture
                double.TryParse(priceString, CultureInfo.InvariantCulture, out double parsedPrice);

                SparePart part = new SparePart
                {
                    SerialNumber = cleanSerialNumber,
                    Name = cleanName,
                    Price = parsedPrice
                };

                partsList.Add(part);
            }
        }
    }
    Console.WriteLine($"Successfully loaded {partsList.Count} spare parts into RAM.");
}
else
{
    Console.WriteLine($"Error: The data file '{filePath}' was not found in the project root directory.");
}

// Main API endpoint supporting filtering, sorting, and full pagination (Hinne 5)
app.MapGet("/spare-parts", (string? name, string? sn, string? sort, int? page) =>
{
    // Start with the full in-memory dataset
    var query = partsList.AsEnumerable();

    // 1. Apply case-insensitive filtering by name
    if (!string.IsNullOrWhiteSpace(name))
    {
        query = query.Where(p => p.Name != null && p.Name.Contains(name, StringComparison.OrdinalIgnoreCase));
    }

    // 2. Apply filtering by serial number
    if (!string.IsNullOrWhiteSpace(sn))
    {
        query = query.Where(p => p.SerialNumber != null && p.SerialNumber.Contains(sn, StringComparison.OrdinalIgnoreCase));
    }

    // 3. Apply global sorting based on price before performing pagination
    if (!string.IsNullOrWhiteSpace(sort))
    {
        if (sort == "price")
        {
            query = query.OrderBy(p => p.Price);
        }
        else if (sort == "-price")
        {
            query = query.OrderByDescending(p => p.Price);
        }
    }

    // 4. Implement pagination mechanics (30 results per page as required)
    int pageSize = 30;
    int currentPage = page ?? 1; // Default to page 1 if not specified
    if (currentPage < 1) currentPage = 1;

    // Calculate items to skip and take the specified page chunk
    var paginatedResult = query
        .Skip((currentPage - 1) * pageSize)
        .Take(pageSize)
        .ToList();

    // Return the final processed subset as a JSON response
    return Results.Ok(paginatedResult);
});

// Root route for initial verification
app.MapGet("/", () => "Server is running perfectly with zero warnings!");

app.Run();

// Data model representing a single spare part record with nullable types to resolve CS8618 warnings
public class SparePart
{
    public string? SerialNumber { get; set; }
    public string? Name { get; set; }
    public double Price { get; set; }
}