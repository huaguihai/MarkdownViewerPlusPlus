using System;
using System.Linq;
using com.insanitydesign.MarkdownViewerPlusPlus.Core.Helper;
using static com.insanitydesign.MarkdownViewerPlusPlus.MarkdownViewerConfiguration;

namespace com.insanitydesign.MarkdownViewerPlusPlus.Forms
{
    public partial class OptionsPanelPDF : AbstractOptionsPanel
    {
        public override void LoadOptions(Options options)
        {
            this.cmbPDFOrientation.Items.AddRange(Enum.GetNames(typeof(PdfOrientation)));
            this.cmbPDFOrientation.SelectedItem = PdfOrientation.Portrait.ToString();
            this.cmbPDFOrientation.SelectedItem = options.pdfOrientation.ToString();

            this.cmbPDFPageSize.Items.AddRange(Enum.GetNames(typeof(PdfPageSize)));
            this.cmbPDFPageSize.SelectedItem = PdfPageSize.A4.ToString();
            this.cmbPDFPageSize.SelectedItem = options.pdfPageSize.ToString();

            int[] margins = options.GetMargins();
            this.numMarginLeft.Value = margins[0];
            this.numMarginTop.Value = margins[1];
            this.numMarginRight.Value = margins[2];
            this.numMarginBottom.Value = margins[3];

            this.chkOpenPDFExport.Checked = options.pdfOpenExport;
        }

        public override void SaveOptions(ref Options options)
        {
            PdfOrientation pdfOrientation;
            if (Enum.TryParse<PdfOrientation>(this.cmbPDFOrientation.SelectedItem.ToString(), out pdfOrientation))
            {
                options.pdfOrientation = pdfOrientation;
            }
            PdfPageSize pdfPageSize;
            if (Enum.TryParse<PdfPageSize>(this.cmbPDFPageSize.SelectedItem.ToString(), out pdfPageSize))
            {
                options.pdfPageSize = pdfPageSize;
            }
            options.margins = this.numMarginLeft.Value + "," + this.numMarginTop.Value + "," + this.numMarginRight.Value + "," + this.numMarginBottom.Value;
            options.pdfOpenExport = this.chkOpenPDFExport.Checked;
        }
    }
}
