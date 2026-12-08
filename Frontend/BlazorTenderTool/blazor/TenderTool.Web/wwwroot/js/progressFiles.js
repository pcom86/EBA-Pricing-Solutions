export async function download(fileName, content) {
    const bytes = await content.arrayBuffer();
    const anchor = document.createElement("a");
    const url = URL.createObjectURL(new Blob([bytes], { type: "application/octet-stream" }));
    try {
        anchor.href = url;
        anchor.download = fileName;
        document.body.appendChild(anchor);
        anchor.click();
    } finally {
        anchor.remove();
        URL.revokeObjectURL(url);
    }
}
