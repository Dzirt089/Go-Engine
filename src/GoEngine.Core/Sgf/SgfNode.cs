namespace GoEngine.Core;

using System.Collections.ObjectModel;

/// <summary>Узел дерева SGF: свойства в порядке записи и дочерние варианты.</summary>
/// <remarks>
/// <para>
/// Свойства хранятся сырыми значениями и в том порядке, в каком встретились в файле. Повтор
/// имени (<c>AB[aa]AB[bb]</c>) и несколько значений одного свойства (<c>AB[aa][bb]</c>) — разные
/// случаи, и оба сохраняются: иначе круг «прочитал → записал → прочитал» терял бы данные.
/// </para>
/// <para>
/// Узел — часть дерева, а не самостоятельный список: родитель и дети образуют структуру вариантов.
/// Корень дерева создаётся без родителя; <see cref="SgfTree"/> проверяет это.
/// </para>
/// </remarks>
public sealed class SgfNode
{
    private readonly List<SgfNode> _children = [];
    private readonly List<SgfProperty> _properties = [];
    private readonly ReadOnlyCollection<SgfNode> _childrenView;
    private readonly ReadOnlyCollection<SgfProperty> _propertiesView;

    /// <summary>Создаёт отдельный узел без родителя и свойств.</summary>
    public SgfNode()
    {
        _childrenView = _children.AsReadOnly();
        _propertiesView = _properties.AsReadOnly();
    }

    private SgfNode(SgfNode parent)
        : this() => Parent = parent;

    /// <summary>Родительский узел или <c>null</c> у корня.</summary>
    public SgfNode? Parent { get; private set; }

    /// <summary>Признак корня готового дерева: такой узел нельзя переподчинить другому.</summary>
    /// <remarks>
    /// Корень дерева не имеет родителя, поэтому одной проверки <see cref="Parent"/> мало:
    /// без этого признака корень одного дерева можно было бы сделать ребёнком другого и получить
    /// узел, принадлежащий двум деревьям сразу. Признак ставит <see cref="SgfTree"/>.
    /// </remarks>
    internal bool IsTreeRoot { get; set; }

    /// <summary>Дочерние узлы в порядке записи: первый ребёнок продолжает главную линию.</summary>
    public IReadOnlyList<SgfNode> Children => _childrenView;

    /// <summary>Свойства узла в порядке появления, включая повторы имён.</summary>
    public IReadOnlyList<SgfProperty> Properties => _propertiesView;

    /// <summary>Добавляет дочерний узел к текущему.</summary>
    /// <returns>Новый узел, уже связанный с текущим как ребёнок.</returns>
    public SgfNode AddChild()
    {
        var child = new SgfNode(this);
        _children.Add(child);

        return child;
    }

    /// <summary>Добавляет существующий узел в качестве ребёнка.</summary>
    /// <param name="child">Отделённый узел без родителя.</param>
    /// <exception cref="ArgumentNullException">Узел не передан.</exception>
    /// <exception cref="ArgumentException">Узел уже принадлежит дереву, является корнем другого
    /// дерева или создаёт цикл.</exception>
    public void AddChild(SgfNode child)
    {
        ArgumentNullException.ThrowIfNull(child);

        if (child.Parent is not null)
        {
            throw new ArgumentException("Узел уже принадлежит дереву.", nameof(child));
        }

        if (child.IsTreeRoot)
        {
            throw new ArgumentException("Корень готового дерева SGF нельзя переподчинить.", nameof(child));
        }

        for (SgfNode? ancestor = this; ancestor is not null; ancestor = ancestor.Parent)
        {
            if (ReferenceEquals(ancestor, child))
            {
                throw new ArgumentException("Узел не может быть потомком самого себя.", nameof(child));
            }
        }

        child.Parent = this;
        _children.Add(child);
    }

    /// <summary>Добавляет свойство с одним или несколькими значениями.</summary>
    /// <param name="name">Имя свойства: заглавные латинские буквы.</param>
    /// <param name="values">Значения свойства в порядке записи; хотя бы одно.</param>
    /// <returns>Добавленное свойство.</returns>
    /// <exception cref="ArgumentException">Имя пустое, содержит недопустимый символ или значений нет.</exception>
    public SgfProperty AddProperty(string name, params string[] values)
    {
        var property = new SgfProperty(name, values);
        _properties.Add(property);

        return property;
    }

    /// <summary>Добавляет готовое свойство в конец узла.</summary>
    /// <param name="property">Свойство SGF.</param>
    /// <exception cref="ArgumentNullException">Свойство не передано.</exception>
    public void AddProperty(SgfProperty property)
    {
        ArgumentNullException.ThrowIfNull(property);

        _properties.Add(property);
    }

    /// <summary>Возвращает первое значение первого свойства с указанным именем.</summary>
    /// <param name="name">Имя свойства.</param>
    /// <returns>Значение или <c>null</c>, если свойства нет.</returns>
    /// <exception cref="ArgumentException">Имя пустое или состоит из пробелов.</exception>
    public string? GetValue(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        foreach (var property in _properties)
        {
            if (string.Equals(property.Name, name, StringComparison.Ordinal))
            {
                return property.Values[0];
            }
        }

        return null;
    }

    /// <summary>Возвращает все значения свойства с учётом повторов имени.</summary>
    /// <param name="name">Имя свойства.</param>
    /// <returns>Значения в порядке появления или пустой список, если свойства нет.</returns>
    /// <exception cref="ArgumentException">Имя пустое или состоит из пробелов.</exception>
    public IReadOnlyList<string> GetValues(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        List<string> values = [];

        foreach (var property in _properties)
        {
            if (string.Equals(property.Name, name, StringComparison.Ordinal))
            {
                values.AddRange(property.Values);
            }
        }

        return values.AsReadOnly();
    }
}

/// <summary>Свойство SGF: имя и одно или несколько сырых значений.</summary>
/// <remarks>
/// Значения не разбираются по смыслу: координаты, числа и текст остаются строками. Смысл
/// появляется при преобразовании дерева в партию или при чтении конкретных свойств.
/// </remarks>
public sealed class SgfProperty
{
    private readonly ReadOnlyCollection<string> _values;

    /// <summary>Создаёт свойство SGF.</summary>
    /// <param name="name">Имя свойства: одна или несколько заглавных латинских букв.</param>
    /// <param name="values">Значения в порядке записи; хотя бы одно.</param>
    /// <exception cref="ArgumentException">Имя пустое, содержит недопустимый символ или значений нет.</exception>
    /// <exception cref="ArgumentNullException">Список значений не передан.</exception>
    public SgfProperty(string name, IReadOnlyList<string> values)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(values);

        foreach (var symbol in name)
        {
            if (!char.IsAsciiLetterUpper(symbol))
            {
                throw new ArgumentException("Имя свойства SGF состоит только из заглавных латинских букв.", nameof(name));
            }
        }

        if (values.Count == 0)
        {
            throw new ArgumentException("У свойства SGF должно быть хотя бы одно значение.", nameof(values));
        }

        // null в списке значений дал бы NullReferenceException при записи или разборе:
        // отказ на входе дешевле и понятнее, чем падение через несколько шагов.
        for (var index = 0; index < values.Count; index++)
        {
            if (values[index] is null)
            {
                throw new ArgumentException("Значение свойства SGF не может быть null.", nameof(values));
            }
        }

        string[] copy = [.. values];
        _values = Array.AsReadOnly(copy);
        Name = name;
    }

    /// <summary>Имя свойства.</summary>
    public string Name { get; }

    /// <summary>Сырые значения свойства в порядке записи.</summary>
    public IReadOnlyList<string> Values => _values;
}
