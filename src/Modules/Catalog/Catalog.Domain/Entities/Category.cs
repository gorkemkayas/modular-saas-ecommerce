using BuildingBlocks.Domain.Events;
using Catalog.Domain.Events;
using Catalog.Domain.Common;
using Catalog.Domain.Exceptions;
using Catalog.Domain.ValueObjects;

namespace Catalog.Domain.Entities
{
    public sealed class Category : IAggregateRoot, IHasDomainEvents
    {
        private readonly List<CategoryChangedDomainEvent> _changes = [];

        IReadOnlyCollection<IDomainEvent> IHasDomainEvents.DomainEvents => _changes.AsReadOnly();

        void IHasDomainEvents.ClearDomainEvents() => _changes.Clear();

        private void RecordChange(CategoryChange kind)
        {
            // Several fields can change together in a single unit of work.
            if (_changes.Any(change => change.Kind == kind))
                return;

            _changes.Add(new CategoryChangedDomainEvent(Guid.NewGuid(), DateTime.UtcNow, StoreId, Id, kind));
        }

        public Guid Id { get; private set; }
        public Guid StoreId { get; private set; }
        public string Name { get; private set; } = default!;
        public Slug Slug { get; private set; } = default!;
        public string? Description { get; private set; }
        public string? ImageUrl { get; private set; }
        public Guid? ParentCategoryId { get; private set; }
        public bool IsActive { get; private set; }
        public int SortOrder { get; private set; }
        public DateTime CreatedAtUtc { get; private set; }
        public DateTime UpdatedAtUtc { get; private set; }

        private Category()
        {
        }

        private Category(
            Guid id,
            Guid storeId,
            string name,
            Slug slug,
            string? description,
            string? imageUrl,
            Guid? parentCategoryId,
            int sortOrder)
        {
            if (storeId == Guid.Empty)
                throw new ArgumentException("StoreId cannot be empty.", nameof(storeId));

            if (string.IsNullOrWhiteSpace(name))
                throw new ArgumentException("Category name cannot be empty.", nameof(name));

            if (parentCategoryId == Guid.Empty)
                throw new ArgumentException("ParentCategoryId cannot be empty guid.", nameof(parentCategoryId));

            Id = id;
            StoreId = storeId;
            Name = name.Trim();
            Slug = slug;
            Description = string.IsNullOrWhiteSpace(description) ? null : description.Trim();
            ImageUrl = string.IsNullOrWhiteSpace(imageUrl) ? null : imageUrl.Trim();
            ParentCategoryId = parentCategoryId;
            SortOrder = sortOrder;
            IsActive = true;
            CreatedAtUtc = DateTime.UtcNow;
            UpdatedAtUtc = DateTime.UtcNow;
        }

        public static Category Create(
            Guid storeId,
            string name,
            Slug slug,
            string? description = null,
            string? imageUrl = null,
            Guid? parentCategoryId = null,
            int sortOrder = 0)
        {
            var category = new Category(Guid.NewGuid(), storeId, name, slug, description, imageUrl, parentCategoryId, sortOrder);
            category.RecordChange(CategoryChange.Created);
            return category;
        }

        public void Rename(string name)
        {
            if (string.IsNullOrWhiteSpace(name))
                throw new ArgumentException("Category name cannot be empty.", nameof(name));

            Name = name.Trim();
            UpdatedAtUtc = DateTime.UtcNow;
            RecordChange(CategoryChange.Updated);
        }

        public void ChangeSlug(Slug slug)
        {
            Slug = slug;
            UpdatedAtUtc = DateTime.UtcNow;
            RecordChange(CategoryChange.Updated);
        }

        public void ChangeDescription(string? description)
        {
            Description = string.IsNullOrWhiteSpace(description) ? null : description.Trim();
            UpdatedAtUtc = DateTime.UtcNow;
            RecordChange(CategoryChange.Updated);
        }

        public void ChangeImageUrl(string? imageUrl)
        {
            ImageUrl = string.IsNullOrWhiteSpace(imageUrl) ? null : imageUrl.Trim();
            UpdatedAtUtc = DateTime.UtcNow;
            RecordChange(CategoryChange.Updated);
        }

        public void ChangeParent(Guid? parentCategoryId)
        {
            if (parentCategoryId == Guid.Empty)
                throw new ArgumentException("ParentCategoryId cannot be empty guid.", nameof(parentCategoryId));

            if (parentCategoryId == Id)
                throw new InvalidCategoryHierarchyException("A category cannot be its own parent.");

            ParentCategoryId = parentCategoryId;
            UpdatedAtUtc = DateTime.UtcNow;
            RecordChange(CategoryChange.ParentChanged);
        }

        public void SetSortOrder(int sortOrder)
        {
            SortOrder = sortOrder;
            UpdatedAtUtc = DateTime.UtcNow;
            RecordChange(CategoryChange.Updated);
        }

        public void Activate()
        {
            if (IsActive)
                return;

            IsActive = true;
            UpdatedAtUtc = DateTime.UtcNow;
            RecordChange(CategoryChange.Activated);
        }

        public void Deactivate()
        {
            if (!IsActive)
                return;

            IsActive = false;
            UpdatedAtUtc = DateTime.UtcNow;
            RecordChange(CategoryChange.Deactivated);
        }
    }
}
