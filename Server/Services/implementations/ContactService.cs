using Agenda2.Database.Context;
using Agenda2.Database.Entities;
using Agenda2.Database.Repositories.Interfaces;
using Agenda2.Shared.DTOs;
using Microsoft.EntityFrameworkCore;

namespace Agenda2.Server.Services;

public class ContactService
{
    private readonly IContactRepository _repository;
    private readonly AppDbContext _context;

    public ContactService(IContactRepository repository, AppDbContext context)
    {
        _repository = repository;
        _context = context;
    }

    public async Task<IEnumerable<ContactDto>> GetAllContactsAsync()
    {
        var contacts = await _repository.GetAllAsync();
        var dtos = new List<ContactDto>();
        foreach (var c in contacts)
        {
            dtos.Add(await MapToDtoAsync(c));
        }
        return dtos;
    }

    public async Task<ContactDto?> GetContactByIdAsync(Guid id)
    {
        var contact = await _repository.GetByIdAsync(id);
        if (contact == null) return null;
        return await MapToDtoAsync(contact);
    }

    public async Task<ContactDto> CreateContactAsync(ContactDto contactDto)
    {
        var contact = new Contact
        {
            Nome = FormatName(contactDto.Nome),
            Cognome = FormatName(contactDto.Cognome),
            Email = contactDto.Email,
            Telefono = contactDto.Telefono,
            Dob = contactDto.Dob,
            FotoProfilo = "default_user.png",
            Created = DateTime.Now,
            Update = DateTime.Now
        };

        foreach (var addrDto in contactDto.Addresses)
        {
            var existingAddress = await _context.Addresses
                .FirstOrDefaultAsync(a => a.Street == addrDto.Street && a.City == addrDto.City && a.ZipCode == addrDto.ZipCode && !a.IsDeleted);

            if (existingAddress == null)
            {
                existingAddress = new Address { Street = addrDto.Street, City = addrDto.City, ZipCode = addrDto.ZipCode, IsDeleted = false };
                _context.Addresses.Add(existingAddress);
                await _context.SaveChangesAsync();
            }
            contact.ContactAddresses.Add(new ContactAddress { AddressId = existingAddress.Id, IsDeleted = false });
        }

        foreach (var relDto in contactDto.Relationships)
        {
            if (relDto.RelativeId == Guid.Empty) continue;
            contact.Relationships.Add(new Relationship
            {
                RelationshipType = relDto.RelationshipType,
                RelativeId = relDto.RelativeId,
                IsDeleted = false
            });
        }

        var created = await _repository.CreateAsync(contact);
        return await MapToDtoAsync(created);
    }

    public async Task UpdateContactAsync(Guid id, ContactDto contactDto)
    {
        var contact = await _context.Contacts
            .Include(c => c.ContactAddresses)
            .Include(c => c.Relationships)
            .FirstOrDefaultAsync(c => c.Id == id);

        if (contact == null) return;

        contact.Nome = FormatName(contactDto.Nome);
        contact.Cognome = FormatName(contactDto.Cognome);
        contact.Email = contactDto.Email;
        contact.Telefono = contactDto.Telefono;
        contact.Dob = contactDto.Dob;
        contact.Update = DateTime.Now;

        await _context.SaveChangesAsync();

        foreach (var ca in contact.ContactAddresses.ToList())
        {
            if (!contactDto.Addresses.Any(a => a.Id == ca.AddressId))
            {
                ca.IsDeleted = true;
            }
        }
        await _context.SaveChangesAsync();

        foreach (var addrDto in contactDto.Addresses)
        {
            if (addrDto.Id != Guid.Empty) continue;

            var existingAddress = await _context.Addresses
                .FirstOrDefaultAsync(a => a.Street == addrDto.Street && a.City == addrDto.City && a.ZipCode == addrDto.ZipCode && !a.IsDeleted);

            if (existingAddress == null)
            {
                existingAddress = new Address { Street = addrDto.Street, City = addrDto.City, ZipCode = addrDto.ZipCode, IsDeleted = false };
                _context.Addresses.Add(existingAddress);
                await _context.SaveChangesAsync();
            }

            var existingLink = contact.ContactAddresses
                .FirstOrDefault(ca => ca.AddressId == existingAddress.Id);

            if (existingLink != null)
            {
                existingLink.IsDeleted = false;
            }
            else
            {
                contact.ContactAddresses.Add(new ContactAddress { AddressId = existingAddress.Id, IsDeleted = false });
            }
        }

        foreach (var rel in contact.Relationships.ToList())
        {
            if (!contactDto.Relationships.Any(r => r.RelativeId == rel.RelativeId && r.RelationshipType == rel.RelationshipType))
            {
                rel.IsDeleted = true;
            }
        }
        await _context.SaveChangesAsync();

        foreach (var relDto in contactDto.Relationships)
        {
            if (relDto.RelativeId == Guid.Empty) continue;

            var existingRel = contact.Relationships
                .FirstOrDefault(r => r.RelativeId == relDto.RelativeId && r.RelationshipType == relDto.RelationshipType);

            if (existingRel != null)
            {
                existingRel.IsDeleted = false;
            }
            else
            {
                contact.Relationships.Add(new Relationship
                {
                    RelationshipType = relDto.RelationshipType,
                    RelativeId = relDto.RelativeId,
                    IsDeleted = false
                });
            }
        }

        await _context.SaveChangesAsync();
    }

    public async Task DeleteContactAsync(Guid id)
    {
        var contact = await _context.Contacts
            .Include(c => c.ContactAddresses)
            .Include(c => c.Relationships)
            .FirstOrDefaultAsync(c => c.Id == id);

        if (contact != null)
        {
            contact.IsDeleted = true;
            foreach (var ca in contact.ContactAddresses) ca.IsDeleted = true;
            foreach (var rel in contact.Relationships) rel.IsDeleted = true;

            await _context.SaveChangesAsync();
        }
    }

    // MODIFICATO: Ora è ASYNC per calcolare la pizza preferita
    private async Task<ContactDto> MapToDtoAsync(Contact c)
    {
        // Calcolo della pizza preferita basato sulla somma delle quantità ordinate
        string? pizzaPreferita = null;

        var topPizzaInfo = await _context.Orders
            .Where(o => o.ContactId == c.Id && !o.IsDeleted)
            .SelectMany(o => o.OrderItems)
            .Where(oi => oi.Pizza != null)
            .GroupBy(oi => new { oi.PizzaId, oi.Pizza!.Name })
            .Select(g => new
            {
                PizzaName = g.Key.Name,
                TotalQuantity = g.Sum(oi => oi.Quantity)
            })
            .OrderByDescending(x => x.TotalQuantity)
            .FirstOrDefaultAsync();

        if (topPizzaInfo != null)
        {
            pizzaPreferita = $"{topPizzaInfo.PizzaName} (ordinata {topPizzaInfo.TotalQuantity} volte)";
        }

        return new ContactDto
        {
            Id = c.Id,
            Nome = c.Nome,
            Cognome = c.Cognome,
            Email = c.Email,
            Telefono = c.Telefono,
            Dob = c.Dob,
            PizzaPreferita = pizzaPreferita, // Assegniamo il dato calcolato
            Addresses = c.ContactAddresses.Where(ca => !ca.IsDeleted).Select(ca => new AddressDto
            {
                Id = ca.Address!.Id,
                Street = ca.Address.Street,
                City = ca.Address.City,
                ZipCode = ca.Address.ZipCode
            }).ToList(),
            Relationships = c.Relationships
                .Where(r => !r.IsDeleted && (r.Relative == null || !r.Relative.IsDeleted))
                .Select(r => new RelationshipDto
                {
                    Id = r.Id,
                    RelationshipType = r.RelationshipType,
                    RelativeId = r.RelativeId,
                    RelativeIdString = r.RelativeId.ToString(),
                    RelativeName = r.Relative != null ? $"{r.Relative.Nome} {r.Relative.Cognome}" : "Sconosciuto"
                }).ToList()
        };
    }

    private string FormatName(string? input)
    {
        if (string.IsNullOrWhiteSpace(input))
            return string.Empty;

        input = input.Trim().ToLower();
        return char.ToUpper(input[0]) + input.Substring(1);
    }
}