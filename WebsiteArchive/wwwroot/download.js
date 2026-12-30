export async function downloadFile(fileName, contentStream, contentType = "text/tab-separated-values;charset=utf-8") {
    const content = await contentStream.arrayBuffer();
    const url = URL.createObjectURL(new Blob([content], { type: contentType }));
    try {
        const link = document.createElement("a");
        link.href = url;
        link.download = fileName;
        document.body.appendChild(link);
        link.click();
        link.remove();
    } finally {
        URL.revokeObjectURL(url);
    }
}
