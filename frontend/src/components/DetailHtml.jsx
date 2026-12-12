function DetailHtml({ html }) {
  if (!html) return null;

  return (
    <div
      className="detail-html"
      // HTML is allow-list sanitized by HtmlContentCleaner before it reaches the API.
      dangerouslySetInnerHTML={{ __html: html }}
    />
  );
}

export default DetailHtml;
