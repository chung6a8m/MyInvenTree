"""Run via manage.py shell on the disposable Task 10 database only."""
import json
import os
from pathlib import Path
from django.contrib.auth import get_user_model
from django.contrib.auth.models import Group
from django.contrib.contenttypes.models import ContentType
from django.core.files.base import ContentFile
from allauth.account.models import EmailAddress
from users.models import UserProfile, RuleSet
from part.models import Part, PartCategory, PartCategoryParameterTemplate
from company.models import Company, ManufacturerPart, SupplierPart
from common.models import Attachment, Parameter, ParameterTemplate
from stock.models import StockItem

def seed():
    root = Path(os.environ["RUNNER_TEMP"]).resolve()
    assert Path(os.environ["INVENTREE_DB_NAME"]).resolve().parent == root
    # Compare the independent SQL reader with actual pinned Django metadata.
    import importlib.util
    import sys
    scripts = Path(os.environ["GITHUB_WORKSPACE"]) / "scripts"
    sys.path.insert(0, str(scripts))
    spec = importlib.util.spec_from_file_location("p2_capture", scripts / "capture-p2-catalog.py")
    capture = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(capture)
    models = {"parts":Part,"companies":Company,"manufacturers":ManufacturerPart,
              "suppliers":SupplierPart,"templates":ParameterTemplate,
              "category_parameters":PartCategoryParameterTemplate,"parameters":Parameter,
              "attachments":Attachment,"stock":StockItem}
    assert capture.TABLES == {k:model._meta.db_table for k,model in models.items()}, "Snapshot table mapping differs from ORM"
    assert PartCategory._meta.db_table == "part_partcategory"
    password = os.environ["P0_CAPTURE_PASSWORD"]
    User = get_user_model()
    actors = {}
    for role in ("admin", "editor", "readonly", "restricted"):
        name = "p2-" + role
        if role == "admin":
            user = User.objects.create_superuser(name, name + "@example.invalid", password)
        else:
            user = User.objects.create_user(name, name + "@example.invalid", password)
        UserProfile.objects.get_or_create(user=user)
        EmailAddress.objects.create(user=user, email=user.email, verified=True, primary=True)
        actors[role] = user
    for role, rules in (("editor", ("part_category",)), ("readonly", ("part_category", "part", "purchase_order"))):
        group = Group.objects.create(name="p2-" + role)
        for name in rules:
            RuleSet.objects.update_or_create(group=group, name=name, defaults={
                "can_view": True, "can_add": role == "editor", "can_change": role == "editor",
                "can_delete": role == "editor",
            })
        actors[role].groups.add(group)
    category = PartCategory.objects.create(name="P2 root", description="P2 synthetic")
    other = PartCategory.objects.create(name="P2 other", description="P2 synthetic")
    PartCategory.objects.create(name="P2 child", description="P2 synthetic", parent=category)
    part = Part.objects.create(name="P2 part", description="P2 synthetic", category=category, purchaseable=True)
    company = Company.objects.create(name="P2 company", description="P2 synthetic", is_supplier=True, is_manufacturer=True)
    manufacturer = ManufacturerPart.objects.create(part=part, manufacturer=company, MPN="P2 MPN")
    supplier = SupplierPart.objects.create(part=part, supplier=company, manufacturer_part=manufacturer, SKU="P2 SKU", pack_quantity="1")
    ct = ContentType.objects.get_for_model(Part)
    template = ParameterTemplate.objects.create(name="P2 template", description="P2 synthetic", model_type=ct)
    category_param = PartCategoryParameterTemplate.objects.create(category=category, template=template, default_value="P2 value")
    param = Parameter.objects.create(model_type=ct, model_id=part.pk, template=template, data="P2 value", updated_by=actors["admin"])
    attachment = Attachment(model_type="part", model_id=part.pk, comment="P2 synthetic", upload_user=actors["admin"])
    attachment.attachment = ContentFile(b"P2 synthetic file\n", name="p2.txt")
    attachment.save(rebuild=False)
    ids = {k: v.pk for k,v in dict(category=category, other=other, part=part, company=company,
        manufacturer=manufacturer, supplier=supplier, template=template, category_param=category_param,
        param=param, attachment=attachment).items()}
    (root / "p2-ids.json").write_text(json.dumps(ids), encoding="utf-8")
    (root / "p0-part-id").write_text(str(part.pk), encoding="ascii")
    print("Task 10 synthetic seed ready.")

seed()
