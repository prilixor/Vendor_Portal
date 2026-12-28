using Prilixor.VendorPortal.Application.Admin.WebsiteContent;

namespace Prilixor.VendorPortal.Tests;

public class PublicSitemapTests
{
    [Fact]
    public void Includes_published_city_pages_when_the_section_is_on()
    {
        var xml = PublicSitemap.Build(true, ["ahmedabad", "vadodara"]);

        Assert.Contains("https://blinksmed.com/rent</loc>", xml);
        Assert.Contains("https://blinksmed.com/rent/ahmedabad</loc>", xml);
        Assert.Contains("https://blinksmed.com/rent/vadodara</loc>", xml);
        Assert.DoesNotContain("https://blinksmed.com/rent/mumbai</loc>", xml);
    }

    [Fact]
    public void Omits_city_pages_when_the_section_is_off()
    {
        var xml = PublicSitemap.Build(false, ["ahmedabad"]);

        Assert.DoesNotContain("https://blinksmed.com/rent</loc>", xml);
        Assert.DoesNotContain("https://blinksmed.com/rent/", xml);
        Assert.Contains("https://blinksmed.com/about</loc>", xml);
    }

    [Fact]
    public void Normalizes_a_city_name_into_a_page_address()
    {
        Assert.Equal("new-delhi", RentalCityDefaults.NormalizeSlug(null, "New Delhi"));
        Assert.Equal("ahmedabad", RentalCityDefaults.NormalizeSlug(" Ahmedabad ", "Ignored"));
        Assert.Null(RentalCityDefaults.NormalizeSlug("...", "..."));
    }
}
