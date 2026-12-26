using Cards;
using JDG.Domain.Enums;
using JDG.Infrastructure.Cards;
using UnityEngine;

public class PhysicalCardDisplay : MonoBehaviour
{
    private InGameCard card;
    private bool isFaceHidden = true;
    private MeshRenderer meshRenderer;

    /// <summary>
    /// The highest <see cref="SortingOrder"/> of a card.
    /// </summary>
    public const int TopSortingOrder = 2;

    /// <summary>
    /// Gets or sets the card associated with this display. Setting the card will also update its display.
    /// </summary>
    public InGameCard Card 
    {
        get => card;
        set 
        {
            card = value;
            UpdateCardDisplay();
        }
    }
    
    /// <summary>
    /// The default material to be used when a card is not set or when it's face hidden.
    /// </summary>
    public Material defaultMaterial;
    
    /// <summary>
    /// Indicates whether the card face is hidden.
    /// </summary>
    public bool IsFaceHidden => isFaceHidden;

    /// <summary>
    /// The cards of a column overlap at the same height: the invocation is above its equipment, so that its attack and
    /// its defense stay visible, and the equipment is above the effect card.
    /// </summary>
    public int SortingOrder => card?.Type switch
    {
        CardType.Invocation => TopSortingOrder,
        CardType.Equipment => 1,
        _ => 0
    };

    /// <summary>
    /// Initialization of components.
    /// </summary>
    private void Awake()
    {
        meshRenderer = GetComponent<MeshRenderer>();
        meshRenderer.material = defaultMaterial;
    }

    /// <summary>
    /// Hides the face of the card.
    /// </summary>
    public void Hide()
    {
        isFaceHidden = true;
        meshRenderer.material = defaultMaterial;
    }

    /// <summary>
    /// Displays the card face. If the card is not set, the default material is shown.
    /// </summary>
    public void Display()
    {
        isFaceHidden = false;
        meshRenderer.material = Card != null ? Card.MaterialCard : defaultMaterial;
    }
    
    /// <summary>
    /// Updates the card's material display based on its status and assigned card.
    /// </summary>
    private void UpdateCardDisplay()
    {
        if (isFaceHidden || card == null)
        {
            meshRenderer.material = defaultMaterial;
            return;
        }

        if (card != null)
        {
            meshRenderer.material = card.MaterialCard;
        }
    }
}