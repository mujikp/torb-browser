namespace TORB;

public sealed partial class BrowserForm
{
    internal Func<HttpReferenceReviewRequiredException, bool>? ConfirmHttpReferencesForTests;

    private bool ConfirmHttpReferences(HttpReferenceReviewRequiredException review)
    {
        if (ConfirmHttpReferencesForTests != null)
            return ConfirmHttpReferencesForTests(review);
        using var confirmation = new HttpReferenceReviewForm(review, Palette);
        return confirmation.ShowDialog(this) == DialogResult.OK;
    }
}
