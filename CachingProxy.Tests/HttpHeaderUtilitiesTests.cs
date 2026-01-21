namespace CachingProxy.Tests;

public class HttpHeaderUtilitiesTests
{
    [Theory]
    [InlineData("Connection")]
    [InlineData("Keep-Alive")]
    [InlineData("Proxy-Authorization")]
    [InlineData("Transfer-Encoding")]
    [InlineData("Upgrade")]
    public void IsHopByHop_WithHopByHopHeader_ReturnsTrue(string headerName)
    {
        // Act
        var result = HttpHeaderUtilities.IsHopByHop(headerName);

        // Assert
        result.Should().BeTrue();
    }

    [Theory]
    [InlineData("Content-Type")]
    [InlineData("Content-Length")]
    [InlineData("Cache-Control")]
    [InlineData("Accept")]
    [InlineData("Authorization")]
    public void IsHopByHop_WithNonHopByHopHeader_ReturnsFalse(string headerName)
    {
        // Act
        var result = HttpHeaderUtilities.IsHopByHop(headerName);

        // Assert
        result.Should().BeFalse();
    }

    [Fact]
    public void IsHopByHop_IsCaseInsensitive()
    {
        // Act & Assert
        HttpHeaderUtilities.IsHopByHop("connection").Should().BeTrue();
        HttpHeaderUtilities.IsHopByHop("CONNECTION").Should().BeTrue();
        HttpHeaderUtilities.IsHopByHop("Connection").Should().BeTrue();
    }

    [Theory]
    [InlineData("Content-Type")]
    [InlineData("Accept")]
    [InlineData("Authorization")]
    public void ShouldForward_WithNormalHeaders_ReturnsTrue(string headerName)
    {
        // Act
        var result = HttpHeaderUtilities.ShouldForward(headerName);

        // Assert
        result.Should().BeTrue();
    }

    [Theory]
    [InlineData("Connection")]
    [InlineData("Host")]
    [InlineData("Proxy-Authorization")]
    public void ShouldForward_WithHopByHopOrHostHeaders_ReturnsFalse(string headerName)
    {
        // Act
        var result = HttpHeaderUtilities.ShouldForward(headerName);

        // Assert
        result.Should().BeFalse();
    }

    [Fact]
    public void ToDictionary_ExcludesHopByHopHeaders()
    {
        // Arrange
        var response = new HttpResponseMessage();
        response.Headers.Add("Connection", "keep-alive");
        response.Headers.Add("X-Custom-Header", "value");
        response.Content = new StringContent("test");
        response.Content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/json");

        // Act
        var dict = HttpHeaderUtilities.ToDictionary(response.Headers);

        // Assert
        dict.Should().ContainKey("X-Custom-Header");
        dict.Should().NotContainKey("Connection");
    }
}
